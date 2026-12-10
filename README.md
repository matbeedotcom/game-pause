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
- is on your own "Always pause" list.

Browsers, video players, editors such as Blender and Unity, and anything Claude started itself do not count, nor does
anything on your exceptions list.

Not sure why something was or was not picked up? Put it in front and run the watcher with `--probe`
(`GameWatch-*.exe` in the plugin's data folder).

## Options

In the desktop app, open the plugin and choose **Settings**; in a terminal session, run
`/plugin configure game-pause@matbeedotcom`. New sessions use the new values.

| Option | Default | Meaning |
| --- | --- | --- |
| Resume Claude after the game closes (`resumeAfter`) | `1 minute` | `30 seconds`, `1 minute`, `2 minutes`, `5 minutes` or `Never`. A relaunch within this time, even one still loading, keeps Claude paused. With `Never` it stays paused until you ask |
| Exceptions: never pause for these programs (`neverPauseFor`) | empty | Programs that are not games |
| Always pause for these programs (`alwaysPauseFor`) | empty | Games that are not detected by themselves; they count whenever they are full screen |

Both lists are separated by semicolons, and each entry is one of

- a program's path: `C:\Tools\Viewer.exe` (quotes from Explorer's "Copy as path" are fine)
- a folder, for every program in it: `D:\Emulators`
- a program's name, wherever it is: `viewer.exe`

A program on both lists never pauses Claude.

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
