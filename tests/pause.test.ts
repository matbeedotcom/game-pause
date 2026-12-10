import { expect, test } from 'claude-code/testing'
import type { On, SessionState } from 'claude-code'

// The kit's environment has timers its typings leave out.
declare const setTimeout: (fn: () => void, ms: number) => unknown

// Stands in for the engine: a watcher whose lines the test feeds, a session state, and the prompts that enter.
function world(on: On, status: SessionState['status']) {
  const lines: string[] = []
  const waiting: (() => void)[] = []
  const argvs: (readonly string[])[] = []
  const prompts: { text: string; context?: readonly string[] }[] = []

  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('classic.Stop', () => ({}))
  on('process.hookEnv', () => ({ value: { CLAUDE_PLUGIN_ROOT: 'C:/mod', CLAUDE_PLUGIN_DATA: 'C:/data' } }))
  on('process.run', () => ({ value: { exitCode: 0, stdout: 'C:/data/GameWatch.exe\r\n', stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }))
  on('process.spawn', async function* (_, e) {
    argvs.push(e.argv)
    for (;;) {
      while (lines.length > 0) yield { stream: 'stdout' as const, text: lines.shift()! }
      await new Promise<void>(resolve => waiting.push(resolve))
    }
  })
  on('session.info', () => ({ value: { transcriptPath: '', platform: 'windows' as const, state: { status } } }))
  on('ui.status', () => ({ value: undefined }))
  on('prompt.submit', (_, e) => {
    prompts.push({ text: e.text, context: e.context })
    return { text: e.text, context: e.context }
  })

  const say = async (event: 'start' | 'stop') => {
    const line = `{"event":"${event}","name":"helldivers2"}\r\n`
    lines.push(line.slice(0, 9), line.slice(9)) // a line may come in pieces
    waiting.splice(0).forEach(wake => wake())
    await new Promise<void>(resolve => setTimeout(resolve, 50))
  }
  return { argvs, prompts, say }
}

const START = { cwd: 'C:/work', surface: null, isInteractive: false } as const

test('a working session is asked to pause, then to carry on', async ($, on) => {
  const { prompts, say } = world(on, 'busy')
  await $.session.start(START)
  await say('start')
  expect(prompts.length).toBe(1)
  expect(prompts[0]!.text).toContain('helldivers2')
  expect(prompts[0]!.text).toContain('Pause your work now')

  await $.prompt.submit({ text: 'a job finished', wait: false, origin: { kind: 'composer' } })
  expect(prompts[1]!.context![0]).toContain('this session is paused')

  await say('stop')
  expect(prompts[2]!.text).toContain('Carry on')
})

test('an idle session is left alone but told about the game', async ($, on) => {
  const { prompts, say } = world(on, 'idle')
  await $.session.start(START)
  await say('start')
  expect(prompts.length).toBe(0)

  await $.prompt.submit({ text: 'hello', wait: false, origin: { kind: 'composer' } })
  expect(prompts[0]!.context![0]).toContain('needs the GPU')

  await say('stop')
  expect(prompts.length).toBe(1)
  await $.prompt.submit({ text: 'hello again', wait: false, origin: { kind: 'composer' } })
  expect(prompts[1]!.context).toBeUndefined()
})

test('a session with only background jobs running is asked to pause', async ($, on) => {
  const { prompts, say } = world(on, 'idle')
  await $.session.start(START)
  await $.classic.Stop({
    stop_hook_active: false,
    background_tasks: [{ id: 'b1', type: 'shell', status: 'running', description: 'train' }],
  })
  await say('start')
  expect(prompts.length).toBe(1)
})

test('the resume delay defaults to a minute', async ($, on) => {
  const { argvs, say } = world(on, 'idle')
  await $.session.start(START)
  await say('start')
  expect(argvs[0]).toEqual(['C:/data/GameWatch.exe', '--end-delay', '60'])
})

test('the resume delay can be changed', { options: { resumeAfter: '5 minutes' } }, async ($, on) => {
  const { argvs, say } = world(on, 'idle')
  await $.session.start(START)
  await say('start')
  expect(argvs[0]).toEqual(['C:/data/GameWatch.exe', '--end-delay', '300'])
})

test('with resuming off, a paused session stays paused', { options: { resumeAfter: 'Never' } }, async ($, on) => {
  const { prompts, say } = world(on, 'busy')
  await $.session.start(START)
  await say('start')
  expect(prompts[0]!.text).toContain('the user will tell you when to carry on')
  await say('stop')
  expect(prompts.length).toBe(1)
})

test(
  'the program lists reach the watcher as typed',
  { options: { neverPauseFor: 'C:\\Tools\\Viewer.exe; D:\\Emulators', alwaysPauseFor: 'mygame.exe' } },
  async ($, on) => {
    const { argvs, say } = world(on, 'idle')
    await $.session.start(START)
    await say('start')
    expect(argvs[0]!.slice(3)).toEqual(['--never', 'C:\\Tools\\Viewer.exe; D:\\Emulators', '--always', 'mygame.exe'])
  },
)
