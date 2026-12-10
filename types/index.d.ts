declare module 'claude-code' {
  interface PluginState {
    'game-pause': {
      /** The full-screen game running now, by program name; null when there is none. */
      game: string | null
      /** Whether this session was asked to pause for it. */
      isPaused: boolean
    }
  }
}
