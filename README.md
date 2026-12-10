# game-pause

Pauses Claude's work when you start a full-screen game, so the game gets the GPU. Windows only; needs
Claude Code 2.1.335 or newer (older versions cannot interrupt a running turn).

When a game goes full screen, every Claude Code session that is working (or has background jobs running)
gets a message asking it to stop the GPU work it started, save progress and end its turn. When the game has
been closed for a minute, the sessions that paused are asked to carry on; relaunch it before then and they
stay paused. Idle sessions are left alone; a
message sent to any session during the game carries a note that the GPU is in use.

## Install

At the prompt of a Claude Code terminal session:

```
/plugin install game-pause --marketplace matbeedotcom/game-pause
```

In the desktop app: **+** next to the prompt box, **Plugins**, **Add marketplace** with
`matbeedotcom/game-pause`, then **Add plugin**.

Or download `game-pause-<version>.zip` from [Releases](https://github.com/matbeedotcom/game-pause/releases),
which has the watcher already compiled, unzip it and run:

```
claude plugin marketplace add <path to the unzipped game-pause folder>
claude plugin install game-pause@matbeedotcom
```

Sessions that are already open need a restart.

## What counts as a game

The window in front covers the whole monitor for about 4 seconds, and the program either

- is a game Windows Game Bar or Steam knows, using at least 200 MB of GPU memory, or
- is any other program using at least 1 GB of GPU memory, or
- is on your own "Always a game" list.

Browsers, video players, editors such as Blender and Unity, and anything Claude started itself never count.

Not sure why something was or was not picked up? Put it in front and run the watcher with `--probe`
(`GameWatch-*.exe` in the plugin's data folder).

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `autoResume` | `true` | Ask paused sessions to carry on after the game. `false`: they stay paused until you ask |
| `resumeDelaySeconds` | `60` | How long the game must stay closed before sessions resume (0 to 3600). A relaunch within this time, even one still loading, keeps them paused |
| `games` | empty | Programs that always count when full screen, e.g. `mygame.exe, other.exe` |
| `ignore` | empty | Programs that never count |

Change them with `/plugin configure game-pause@matbeedotcom` in a terminal session.

## Limits

- The message reaches a working session after the tool call it is in. A long command in the foreground
  finishes (or times out) first.
- It is a request to Claude, not a kill switch: a job that would lose a lot of work may be left running, and
  Claude says so.
- A session open while the game is minimised notices the game when it is next in front.

The watcher is a small C# program (`watcher/GameWatch.cs`) compiled on first use with the compiler that
ships with Windows, unless you installed a release zip, which includes it. It only reads window, process and GPU-counter information; it does not touch the game.

## Development

```
claude plugin validate .
claude plugin test .
powershell -File scripts/package.ps1
```

Every push and pull request runs these on GitHub Actions. To release, raise `version` in
`.claude-plugin/plugin.json` and push to `main`: the workflow builds the zip, tags `v<version>` and publishes
the release. A push that leaves the version alone only builds.

## License

MIT
