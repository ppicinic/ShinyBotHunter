import React, { createContext, useContext, useEffect, useRef, useState } from 'react'
import * as api from '../services/apiClient'
import { IpcSignalRService } from '../services/ipcSignalRService'
import { applyTheme, windowNameFromSearch } from '../utils/theme'
import type {
  ActiveSubscription,
  AppConfig,
  DashboardConfig,
  GameEncounterResponse,
  PhaseInfoResponse,
  RecentEncounter,
  RowCount,
  SubscriptionState
} from '../types/api'

interface AppContextValue {
  config: AppConfig | null
  connectionState: 'connected' | 'disconnected' | 'reconnecting'
  dashboardConfig: DashboardConfig
  subscriptions: SubscriptionState[]
  // The latest list per game set, keyed by the response's game
  recentByGame: Record<string, RecentEncounter[]>
  signalR: IpcSignalRService | null
}

// Empty initial state — the backend sends ReceiveDashboardConfig on connect
// which will populate gamePhases and recentEncounterCount.
const emptyDashboardConfig: DashboardConfig = {
  gamePhases: [],
  recentEncounterCount: 0,
  recentWindows: [],
  pickupGameFiles: [],
  appearance: null,
}

const AppContext = createContext<AppContextValue>({
  config: null,
  connectionState: 'disconnected',
  dashboardConfig: emptyDashboardConfig,
  subscriptions: [],
  recentByGame: {},
  signalR: null
})

// Fetches phase info, initial encounter data and the location's rows from GET /api/phaseinfo/{game}/{phase}[/{gameFileName}]
async function fetchWrappedPhaseInfo(
  apiUrl: string,
  game: string,
  phase: string,
  gameName?: string | null
): Promise<PhaseInfoResponse | 'notFound' | null> {
  try {
    const response = await api.getSubscriptionPhaseInfo(apiUrl, game, phase, gameName)
    if (response.status === 404) return 'notFound'
    if (!response.ok) return null
    return (await response.json()) as PhaseInfoResponse
  } catch {
    return null
  }
}

function sameSubscription(a: ActiveSubscription, b: ActiveSubscription): boolean {
  return a.game === b.game && a.phase === b.phase && (a.gameName ?? null) === (b.gameName ?? null)
}

// One subscription per pushed (game, phase, game file); kept ones are the same objects, so their data survives
export function syncSubscriptions(
  current: SubscriptionState[],
  gamePhases: ActiveSubscription[]
): { subscriptions: SubscriptionState[]; added: SubscriptionState[] } {
  const kept = current.filter((sub) => gamePhases.some((gp) => sameSubscription(gp, sub)))
  const added: SubscriptionState[] = []
  for (const { game, phase, gameName } of gamePhases) {
    const sub = { game, phase, gameName: gameName ?? null, encounterData: null, rowCounts: {}, phaseInfo: null, rowNames: [], location: null, notFound: false }
    if (!kept.some((s) => sameSubscription(s, sub)) && !added.some((s) => sameSubscription(s, sub))) {
      added.push(sub)
    }
  }
  return { subscriptions: [...kept, ...added], added }
}

// A push names the file that encountered in gameSpecificResponse; a no-file card takes the game-wide counts
function receivesPush(sub: SubscriptionState, response: GameEncounterResponse, game: string, phase: string): boolean {
  return sub.game === game &&
    sub.phase === phase &&
    (sub.gameName === null || sub.gameName in response.gameSpecificResponse)
}

function rowCountsFor(gameName: string | null, data: GameEncounterResponse): Record<string, RowCount> {
  return gameName ? data.gameSpecificResponse[gameName].rowCounts : data.rowCounts
}

export function applyEncounters(
  subs: SubscriptionState[],
  response: GameEncounterResponse,
  game: string,
  phase: string
): SubscriptionState[] {
  return subs.map((sub) => (receivesPush(sub, response, game, phase)
    ? { ...sub, encounterData: response, rowCounts: rowCountsFor(sub.gameName, response) }
    : sub))
}

// The card pairs rows, names and location by position, so all come from the one response, and the row counts with them: a save changes
// those and pushes nothing. The encounter counts stay the push's, so a late response cannot roll them back.
export function applyReread(subs: SubscriptionState[], target: SubscriptionState, response: PhaseInfoResponse): SubscriptionState[] {
  const { phaseInfo, rowNames, location } = response
  const rowCounts = rowCountsFor(target.gameName, response.data)
  return subs.map((sub) => (sameSubscription(sub, target) ? { ...sub, phaseInfo, rowNames, location, rowCounts } : sub))
}

// The milestones with a location a push reaches: their shares change at the first encounter of a new time of day, so they are read again
export function milestonesToReread(
  subs: SubscriptionState[],
  response: GameEncounterResponse,
  game: string,
  phase: string
): SubscriptionState[] {
  return subs.filter((sub) => sub.location !== null && receivesPush(sub, response, game, phase))
}

// RW-2, RW-6: a window's rows are its game sets' lists merged by the bot's running number, newest first, cut to the count.
// null is every game set (the default window). A count of 0 (before the first config push) cuts nothing.
export function mergeRecent(byGame: Record<string, RecentEncounter[]>, games: string[] | null, count: number): RecentEncounter[] {
  const lists = games === null ? Object.values(byGame) : games.map((g) => byGame[g] ?? [])
  const merged = lists.flat().sort((a, b) => b.number - a.number)
  return count > 0 ? merged.slice(0, count) : merged
}

export function AppProvider({ children }: { children: React.ReactNode }): JSX.Element {
  const [config, setConfig] = useState<AppConfig | null>(null)
  const [connectionState, setConnectionState] = useState<'connected' | 'disconnected' | 'reconnecting'>('disconnected')
  const [dashboardConfig, setDashboardConfig] = useState<DashboardConfig>(emptyDashboardConfig)
  const [subscriptions, setSubscriptions] = useState<SubscriptionState[]>([])
  const [recentByGame, setRecentByGame] = useState<Record<string, RecentEncounter[]>>({})
  const signalRRef = useRef<IpcSignalRService | null>(null)
  // Refs so async callbacks always have the latest values without stale closures
  const configRef = useRef<AppConfig | null>(null)
  // Written only by the effect below, read by the SignalR callbacks and the rows' re-read timer
  const subscriptionsRef = useRef<SubscriptionState[]>([])

  // Load static config on mount
  useEffect(() => {
    const loadConfig = async (): Promise<void> => {
      const cfg = await window.api.loadConfig()
      configRef.current = cfg
      setConfig(cfg)
    }
    void loadConfig()
  }, [])

  useEffect(() => {
    subscriptionsRef.current = subscriptions
  }, [subscriptions])

  // A response for a subscription that has gone since, after a follows-the-hunt move for one, matches nothing
  const rereadMilestones = (apiUrl: string, targets: SubscriptionState[]): void => {
    const reread = async (target: SubscriptionState): Promise<void> => {
      const result = await fetchWrappedPhaseInfo(apiUrl, target.game, target.phase, target.gameName)
      if (result !== null && result !== 'notFound') {
        setSubscriptions((prev) => applyReread(prev, target, result))
      }
    }
    targets.forEach((target) => void reread(target))
  }

  // The bot's clock, the hunt ending, and an attach, detach or edit of the rows made in another window push nothing, so every milestone,
  // with a location or not, is read again on the rate poll's interval
  useEffect(() => {
    if (!config) return
    const timer = setInterval(
      () => rereadMilestones(config.apiUrl, subscriptionsRef.current),
      config.encounterRatePollingIntervalMs ?? 60000
    )
    return () => clearInterval(timer)
  }, [config])

  // Start SignalR once config is loaded
  useEffect(() => {
    if (!config) return

    const service = new IpcSignalRService()
    signalRRef.current = service

    // The bot's running number starts again at 1 when it restarts, so the lists go with the connection (RW-2)
    const unsubState = service.onConnectionState((state) => {
      setConnectionState(state)
      if (state !== 'connected') setRecentByGame({})
    })

    // ReceiveDashboardConfig: backend sends this on connect and on any admin change.
    // Payload (camelCased by SignalR): { gamePhases: [{game, phase}], recentEncounterCount: N }
    const unsubConfig = service.onDashboardConfig((newConfig) => {
      setDashboardConfig(newConfig)
    })

    const unsubEncounters = service.onEncounters((response: GameEncounterResponse, game: string, phase: string) => {
      // Update subscription encounter data
      setSubscriptions((prev) => applyEncounters(prev, response, game, phase))

      rereadMilestones(config.apiUrl, milestonesToReread(subscriptionsRef.current, response, game, phase))

      setRecentByGame((prev) => ({ ...prev, [response.game]: response.latestEncounters }))
    })

    service.start().catch((err) => {
      console.error('SignalR connection failed:', err)
    })

    return () => {
      unsubState()
      unsubConfig()
      unsubEncounters()
      service.stop()
    }
  }, [config])

  // Sync SignalR group subscriptions and phase info when dashboardConfig changes.
  // Uses functional setSubscriptions to avoid stale closure issues.
  useEffect(() => {
    const service = signalRRef.current
    const cfg = configRef.current
    if (!service || !cfg) return

    // Use functional update to get current subscriptions without stale closure
    setSubscriptions((currentSubs) => {
      const { subscriptions: synced, added } = syncSubscriptions(currentSubs, dashboardConfig.gamePhases)

      // Fetch phase info for new subs
      const fetchFresh = async (fresh: SubscriptionState): Promise<void> => {
        // Fetch phase info + initial encounter data from REST API
        const result = await fetchWrappedPhaseInfo(cfg.apiUrl, fresh.game, fresh.phase, fresh.gameName)
        if (result === 'notFound') {
          setSubscriptions((prev) => prev.map((sub) => (sameSubscription(sub, fresh) ? { ...sub, notFound: true } : sub)))
          return
        }
        if (result !== null) {
          const fill = {
            phaseInfo: result.phaseInfo,
            rowNames: result.rowNames,
            encounterData: result.data,
            rowCounts: rowCountsFor(fresh.gameName, result.data),
            location: result.location
          }
          setSubscriptions((prev) =>
            prev.map((sub) =>
              sameSubscription(sub, fresh)
                ? { ...sub, ...fill }
                : sub
            )
          )

          // Also populate the game set's recent list from the initial REST load
          const { game, latestEncounters } = fill.encounterData
          if (latestEncounters.length > 0) {
            setRecentByGame((prev) => ({ ...prev, [game]: latestEncounters }))
          }
        }
      }
      added.forEach((fresh) => void fetchFresh(fresh))

      return synced
    })
  }, [dashboardConfig])

  // Follow the pushed appearance; before the first push the window keeps its remembered theme
  useEffect(() => {
    if (dashboardConfig.appearance) {
      applyTheme(dashboardConfig.appearance, windowNameFromSearch(window.location.search))
    }
  }, [dashboardConfig.appearance])

  return (
    <AppContext.Provider
      value={{
        config,
        connectionState,
        dashboardConfig,
        subscriptions,
        recentByGame,
        signalR: signalRRef.current
      }}
    >
      {children}
    </AppContext.Provider>
  )
}

export function useAppContext(): AppContextValue {
  return useContext(AppContext)
}
