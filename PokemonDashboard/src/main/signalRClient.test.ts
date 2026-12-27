import { expect, it, vi } from 'vitest'
import { IPC } from '../shared/windowContracts'
import { startSignalR } from './signalRClient'
import { broadcast } from './windowManager'

const { handlers, invoke } = vi.hoisted(() => ({
  handlers: new Map<string, (message: unknown) => void>(),
  invoke: vi.fn(() => Promise.resolve())
}))

vi.mock('@microsoft/signalr', () => ({
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    withUrl = () => this
    withAutomaticReconnect = () => this
    configureLogging = () => this
    build = () => ({
      on: (name: string, handler: (message: unknown) => void) => handlers.set(name, handler),
      onreconnecting: () => {},
      onreconnected: () => {},
      onclose: () => {},
      start: () => Promise.resolve(),
      invoke
    })
  }
}))

vi.mock('./windowManager', () => ({
  broadcast: vi.fn(),
  receivePickupTally: vi.fn(),
  syncPhaseWindows: vi.fn(),
  syncRecentWindows: vi.fn()
}))

it('gives a push to its own game when two games have a milestone of that name', async () => {
  startSignalR('http://localhost')
  handlers.get('ReceiveDashboardConfig')?.({
    gamePhases: [
      { game: 'HGSS', phase: 'Starter' },
      { game: 'RS', phase: 'Starter' }
    ],
    recentWindows: []
  })
  await vi.waitFor(() => expect(invoke).toHaveResolvedTimes(2))

  const response = { game: 'RS', phaseEncounters: { Starter: {} } }
  handlers.get('RecieveEncounters')?.(response)

  expect(broadcast).toHaveBeenLastCalledWith(IPC.signalREncounters, { response, game: 'RS', phase: 'Starter' })
})
