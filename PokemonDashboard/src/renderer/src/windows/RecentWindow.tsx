import React, { useEffect } from 'react'
import { recentWindowTitle } from '../../../shared/windowContracts'
import { RecentPokemonCard } from '../components/RecentPokemonCard'
import { mergeRecent, useAppContext } from '../context/AppContext'

// name is '' for the default window, which shows every game set; a named window shows its entry's game sets.
export function RecentWindow({ name }: { name: string }): JSX.Element {
  const { dashboardConfig, recentByGame } = useAppContext()

  useEffect(() => {
    document.title = recentWindowTitle(name)
  }, [name])

  const games = name === '' ? null : (dashboardConfig.recentWindows.find((w) => w.name === name)?.games ?? [])
  const encounters = mergeRecent(recentByGame, games, dashboardConfig.recentEncounterCount)

  return (
    <div className="window-root h-screen">
      <RecentPokemonCard encounters={encounters} windowChrome />
    </div>
  )
}
