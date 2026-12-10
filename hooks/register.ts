import type { EngineInterface, PluginOptions, Register } from 'claude-code'

const GAME = { plugin: 'game-pause', key: 'game' } as const
const IS_PAUSED = { plugin: 'game-pause', key: 'isPaused' } as const

// How long the game must stay closed for each choice of `resumeAfter`. Never still needs a delay: it is when the
// session stops being told that a game is running.
const DELAY_SECONDS: Record<string, number> = { '30 seconds': 30, '1 minute': 60, '2 minutes': 120, '5 minutes': 300, Never: 60 }

// Background jobs still running when the last turn ended: the session looks idle but its work goes on.
let backgroundJobs = 0

const pauseText = (game: string, isResuming: boolean) =>
  `The user just started a full-screen game (${game}) and needs the GPU. Pause your work now:
1. Start nothing new. Stop the GPU work this session started (training, rendering, inference, model servers, background jobs and subagents doing it), saving a checkpoint first where that is quick. Leave alone every process this session did not start.
2. If stopping a job would lose a lot of work, leave it running and tell the user which one it is and roughly how long it needs.
3. Say in two or three lines what you stopped and what is left to do, then end your turn. Do not wait, poll or schedule a wake-up: ${isResuming ? 'you will be told when the game closes' : 'the user will tell you when to carry on'}.`

const resumeText = (game: string) =>
  `The game (${game}) has closed and the GPU is free. Carry on with the work you paused, restarting what you stopped. If the user has since told you to do something else or to stay paused, follow that instead.`

const pausedNote = (game: string) =>
  `The user is playing a full-screen game (${game}) and this session is paused for it. Unless the user asks for something in this message, do not resume work or start anything that uses the GPU; just end your turn.`

const playingNote = (game: string) =>
  `The user is playing a full-screen game (${game}) that needs the GPU. Do not start work that uses the GPU unless the user asks for it knowing that.`

async function gameStarted($: EngineInterface, game: string, options: PluginOptions) {
  const { value: known } = await $.state.get(GAME)
  if (known === game) return // the plugin reloaded mid-game and its new watcher found the same game
  await $.state.set(GAME, game)

  const { state } = await $.session.info()
  const isWorking = (state !== undefined && state.status !== 'idle') || backgroundJobs > 0
  if (!isWorking) return

  await $.state.set(IS_PAUSED, true)
  $.ui.status(`Pausing for ${game}`)
  await $.prompt.submit({ text: pauseText(game, options.resumeAfter !== 'Never'), wait: false })
}

async function gameClosed($: EngineInterface, game: string, options: PluginOptions) {
  const { value: isPaused } = await $.state.get(IS_PAUSED)
  await $.state.set(GAME, null)
  await $.state.set(IS_PAUSED, false)
  $.ui.status(undefined)
  if (isPaused && options.resumeAfter !== 'Never') {
    await $.prompt.submit({ text: resumeText(game), wait: false })
  }
}

async function watch($: EngineInterface, options: PluginOptions) {
  const { CLAUDE_PLUGIN_ROOT: root, CLAUDE_PLUGIN_DATA: data } = await $.process.hookEnv()
  const build = await $.process.run(
    ['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', `${root}/watcher/build.ps1`, '-OutDir', `${data}`],
    { timeoutMs: 60_000 },
  )
  if (build.exitCode !== 0) throw new Error(build.stderr.trim() || 'the watcher did not build')

  const argv = [build.stdout.trim(), '--end-delay', String(DELAY_SECONDS[String(options.resumeAfter)] ?? 60)]
  if (options.neverPauseFor) argv.push('--never', String(options.neverPauseFor))
  if (options.alwaysPauseFor) argv.push('--always', String(options.alwaysPauseFor))

  let pending = ''
  for await (const { stream, text } of $.process.spawn({ argv })) {
    if (stream !== 'stdout') continue
    const lines = (pending + text).split('\n')
    pending = lines.pop() ?? ''
    for (const line of lines) {
      const { event, name } = JSON.parse(line) as { event: 'start' | 'stop'; name: string }
      // Not awaited: the prompt can take a while to enter, and the next line must still be read.
      void (event === 'start' ? gameStarted($, name, options) : gameClosed($, name, options)).catch(error =>
        $.ui.log(`could not handle game ${event}: ${error}`, { to: 'debug' }),
      )
    }
  }
}

export const register: Register = (on, options) => {
  on('session.start', async ($, e, next) => {
    const started = await next(e)
    if ((await $.session.info()).platform === 'windows') {
      void watch($, options).catch(error => $.ui.toast(`game-pause is off: ${error}`))
    }
    return started
  })

  on('classic.Stop', ($, e, next) => {
    backgroundJobs = e.background_tasks?.length ?? 0
    return next(e)
  })

  on('prompt.submit', async ($, e, next) => {
    const isOurs = e.origin.kind === 'plugin' && e.origin.name === $.plugin.name
    const { value: game } = await $.state.get(GAME)
    if (isOurs || !game) return next(e)

    const { value: isPaused } = await $.state.get(IS_PAUSED)
    const note = isPaused ? pausedNote(game) : playingNote(game)
    return next({ ...e, context: [...(e.context ?? []), note] })
  })
}
