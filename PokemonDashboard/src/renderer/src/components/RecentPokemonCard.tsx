import React from 'react'
import FlipMove from 'react-flip-move'
import type { PokemonData, RecentEncounter } from '../types/api'
import { useAppContext } from '../context/AppContext'
import { PokemonSprite } from './PokemonSprite'
import { WindowCloseButton } from './WindowChrome'

const NATURE_NAMES: Record<number, string> = {
  0: 'Hardy', 1: 'Lonely', 2: 'Brave', 3: 'Adamant', 4: 'Naughty',
  5: 'Bold', 6: 'Docile', 7: 'Relaxed', 8: 'Impish', 9: 'Lax',
  10: 'Timid', 11: 'Hasty', 12: 'Serious', 13: 'Jolly', 14: 'Naive',
  15: 'Modest', 16: 'Mild', 17: 'Quiet', 18: 'Bashful', 19: 'Rash',
  20: 'Calm', 21: 'Gentle', 22: 'Sassy', 23: 'Careful', 24: 'Quirky'
}

const GENDER_SYMBOLS: Record<number, string> = {
  0: '⚲',
  1: '♂',
  2: '♀'
}

interface PokemonEntryRowProps {
  pokemon: PokemonData
}

// FlipMove requires forwardRef on child components
const PokemonEntryRow = React.forwardRef<HTMLDivElement, PokemonEntryRowProps>(
  function PokemonEntryRow({ pokemon }, ref) {
    const ivValues = [
      { label: 'HP', value: pokemon.ivHp },
      { label: 'Atk', value: pokemon.ivAtk },
      { label: 'Def', value: pokemon.ivDef },
      { label: 'SpAtk', value: pokemon.ivSpAtk },
      { label: 'SpDef', value: pokemon.ivSpDef },
      { label: 'Spe', value: pokemon.ivSpe }
    ]

    return (
      <div
        ref={ref}
        className={`p-2 rounded-lg mb-2 ${pokemon.isShiny ? 'shiny-row' : 'bg-card-border/20'}`}
      >
        <div className="flex items-start gap-3">
          {/* Sprite */}
          <div className="flex-shrink-0 w-24 h-24 flex items-center justify-center">
            <PokemonSprite key={`${pokemon.formCode}:${pokemon.isShiny}`} formCode={pokemon.formCode} isShiny={pokemon.isShiny} name={pokemon.name} size={96} />
          </div>

          {/* Main info */}
          <div className="flex-1 min-w-0">
            <div className="flex items-center gap-2 mb-1">
              {pokemon.isShiny && <span className="shiny-glow text-sm">✨</span>}
              <span className={`font-semibold text-sm capitalize ${pokemon.isShiny ? 'shiny-glow' : 'text-white'}`}>
                {pokemon.name}
              </span>
              <span className="text-slate-400 text-xs">{GENDER_SYMBOLS[pokemon.gender] ?? '?'}</span>
              <span className="text-slate-400 text-xs">Lv.{pokemon.level}</span>
              <span className="text-slate-400 text-xs ml-auto">{NATURE_NAMES[pokemon.nature] ?? '?'}</span>
            </div>

            {/* ShinyValue */}
            <div className="flex items-center gap-2 mb-1.5">
              <span className="text-xs text-slate-400">SV:</span>
              <span className={`text-xs font-bold ${pokemon.shinyValue < 8 ? 'shiny-glow' : 'text-slate-300'}`}>
                {pokemon.shinyValue}
              </span>
            </div>

            {/* IVs */}
            <div className="stat-grid">
              {ivValues.map(({ label, value }) => (
                <div key={label} className="stat-cell">
                  <span className="stat-label">{label}</span>
                  <span className={`stat-value ${value === 31 ? 'max' : ''}`}>{value}</span>
                </div>
              ))}
            </div>
          </div>
        </div>
      </div>
    )
  }
)

interface RecentPokemonCardProps {
  encounters: RecentEncounter[]
  windowChrome?: boolean
}

export function RecentPokemonCard({ encounters, windowChrome }: RecentPokemonCardProps): JSX.Element {
  const { connectionState } = useAppContext()

  return (
    <div className="dashboard-card h-full">
      <div className={`card-header ${windowChrome ? 'window-drag-region' : ''}`}>
        <span className="card-header-title">Recent Encounters</span>
        <div className="flex items-center gap-3">
          <span className="text-xs text-slate-500">{encounters.length} shown</span>
          {windowChrome && (
            <>
              <span className={`status-dot ${connectionState}`} />
              <WindowCloseButton />
            </>
          )}
        </div>
      </div>

      <div className="card-body">
        {encounters.length === 0 ? (
          <div className="flex items-center justify-center h-full text-slate-500 text-sm">
            No encounters yet...
          </div>
        ) : (
          <FlipMove
            duration={600}
            easing="ease-out"
            enterAnimation="elevator"
            leaveAnimation="fade"
            typeName={null}
          >
            {encounters.map(({ number, pokemon }) => (
              <PokemonEntryRow key={number} pokemon={pokemon} />
            ))}
          </FlipMove>
        )}
      </div>
    </div>
  )
}
