import { expect, it, vi } from 'vitest'
import { IPC } from '../shared/windowContracts'
import { startSignalR } from './signalRClient'
import { broadcast, syncPickupWindows } from './windowManager'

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
  syncPhaseWindows: vi.fn(),
  syncPickupWindows: vi.fn(),
  syncRecentWindows: vi.fn()
}))

it('gives a push to its own game when two games have a milestone of that name', async () => {
  startSignalR('http://localhost')
  handlers.get('ReceiveDashboardConfig')?.({
    gamePhases: [
      { game: 'HGSS', phase: 'Starter' },
      { game: 'RS', phase: 'Starter' }
    ],
    recentWindows: [],
    pickupGameFiles: []
  })
  await vi.waitFor(() => expect(invoke).toHaveResolvedTimes(2))

  const response = { game: 'RS', phaseEncounters: { Starter: {} } }
  handlers.get('RecieveEncounters')?.(response)

  expect(broadcast).toHaveBeenLastCalledWith(IPC.signalREncounters, { response, game: 'RS', phase: 'Starter' })
})

it('opens Pickup items windows from the pushed list, not from a tally', () => {
  startSignalR('http://localhost')
  vi.mocked(syncPickupWindows).mockClear()

  handlers.get('ReceiveDashboardConfig')?.({ gamePhases: [], recentWindows: [], pickupGameFiles: ['Ruby'] })
  const tally = { gameFileName: 'Sapphire', milestone: 'Route 102', items: [] }
  handlers.get('ReceivePickupItems')?.(tally)

  expect(syncPickupWindows).toHaveBeenCalledExactlyOnceWith(['Ruby'])
  expect(broadcast).toHaveBeenLastCalledWith(IPC.pickupItems, tally)
})
