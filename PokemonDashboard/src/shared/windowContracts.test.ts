import { describe, expect, it } from 'vitest'
import { recentWindowName, recentWindowTitle, recentWindowsToOpen } from './windowContracts'

describe('recentWindowName', () => {
  it('gives recent for the default and recent:<encoded name> for a named window', () => {
    expect(recentWindowName('')).toBe('recent')
    expect(recentWindowName('HGSS stream')).toBe('recent:HGSS%20stream')
    expect(recentWindowName('a:b')).toBe('recent:a%3Ab')
  })
})

describe('recentWindowTitle', () => {
  it('gives the default title and the named title', () => {
    expect(recentWindowTitle('')).toBe('Pokemon Dashboard — Recent Encounters')
    expect(recentWindowTitle('HGSS stream')).toBe('Pokemon Dashboard — Recent Encounters: HGSS stream')
    expect(recentWindowTitle('HGSS stream')).toBe(recentWindowTitle('HGSS stream'))
  })
})

describe('recentWindowsToOpen', () => {
  it('opens only the default window when no named window is set up', () => {
    expect(recentWindowsToOpen([])).toEqual([''])
  })

  it('opens the named windows and not the default', () => {
    expect(
      recentWindowsToOpen([
        { name: 'HGSS stream', games: ['HGSS'] },
        { name: 'RS stream', games: ['RS'] }
      ])
    ).toEqual(['HGSS stream', 'RS stream'])
  })

  it('opens both windows that share a game set', () => {
    expect(
      recentWindowsToOpen([
        { name: 'HGSS stream', games: ['HGSS'] },
        { name: 'Both', games: ['HGSS', 'RS'] }
      ])
    ).toEqual(['HGSS stream', 'Both'])
  })
})
