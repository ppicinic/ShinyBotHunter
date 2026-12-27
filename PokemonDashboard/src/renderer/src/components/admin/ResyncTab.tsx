import React, { useEffect, useState } from 'react'
import { useAppContext } from '../../context/AppContext'
import * as api from '../../services/apiClient'
import type { BotDashboardState, BotMilestones, ResyncChange, ResyncDraft } from '../../types/api'
import { ACTIONABLE_STATES } from './BotControlTab'
import { BUTTON, SELECT } from './MilestoneSelectSection'

interface Shown {
  draft: ResyncDraft | null
  message: string | null
  isError: boolean
}

const NOTHING: Shown = { draft: null, message: null, isError: false }

// A position with no game file is a hunt that opens its own emulators, which has no bot to read.
export function botList(state: BotDashboardState, files: Record<number, string>): { pos: number; label: string; idle: boolean }[] {
  return Object.entries(state)
    .map(([pos, s]) => ({ pos: Number(pos), label: `Bot ${pos}: ${files[Number(pos)]}`, idle: ACTIONABLE_STATES.has(s.eventState) }))
    .filter((b) => b.pos in files)
    .sort((a, b) => a.pos - b.pos)
}

function changesText(count: number): string {
  return `${count} ${count === 1 ? 'change' : 'changes'}`
}

function countsText({ matching, notFound }: ResyncDraft): string {
  return `${matching} already ${matching === 1 ? 'matches' : 'match'}. ${notFound} not found in the party or boxes: left alone.`
}

export async function outcome(call: Promise<Response>, commit: boolean): Promise<Shown> {
  const noReason = commit
    ? 'The commit stopped before it was done. Press Resync to see what is left.'
    : 'The bot could not read the game. Press Resync to try again.'
  try {
    const r = await call
    if (!r.ok) return { draft: null, message: (await r.text()) || noReason, isError: true }
    const draft = await r.json() as ResyncDraft
    if (!commit) return { ...NOTHING, draft }
    return draft.stored
      ? { ...NOTHING, message: `Stored ${changesText(draft.changes.length)}.` }
      : { draft, message: 'Nothing was stored: the changes are no longer the same. This is the new draft.', isError: true }
  } catch (err) {
    console.error('The resync request failed:', err)
    return { draft: null, message: noReason, isError: true }
  }
}

export function ResyncView({ idle, busy, shown: { draft, message, isError }, onRead, onCommit, onCancel }: {
  idle: boolean
  busy: 'read' | 'commit' | null
  shown: Shown
  onRead: () => void
  onCommit: (reviewed: ResyncChange[]) => void
  onCancel: () => void
}): JSX.Element {
  const line = !idle
    ? 'A hunt is running on this bot. Resync works when it waits for Resume or is stopped.'
    : draft?.changes.length === 0
      ? `No changes. ${countsText(draft)}`
      : 'Reads the party and boxes of the running game. Save your game first.'
  return (
    <>
      <button type="button" data-testid="resync-read" onClick={onRead} disabled={!idle || busy !== null} className={BUTTON}>
        {busy === 'read' ? 'Reading...' : 'Resync'}
      </button>
      <div className="w-full space-y-3">
        {message && (
          <div
            data-testid="resync-message"
            className={`text-xs rounded px-3 py-2 ${isError
              ? 'text-red-400 bg-red-900/20 border border-red-700/30'
              : 'text-green-400 bg-green-900/20 border border-green-700/30'}`}
          >
            {message}
          </div>
        )}
        <p className="text-xs text-slate-400">{line}</p>
        {draft && draft.changes.length > 0 && (
          <div data-testid="resync-draft" className="space-y-3">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-left text-xs text-slate-400">
                  <th className="font-normal py-1 pr-2">Change</th>
                  <th className="font-normal py-1 pr-2">Milestone</th>
                  <th className="font-normal py-1">PID</th>
                </tr>
              </thead>
              <tbody>
                {draft.changes.map((c, i) => (
                  <tr key={i} className="border-t border-card-border align-top">
                    <td className="py-2 pr-2">
                      {c.from === null
                        ? <><span className="text-xs px-1.5 py-0.5 mr-1.5 rounded text-green-400 bg-green-900/20 border border-green-700/30">New</span>{c.to}</>
                        : `${c.from} → ${c.to}`}
                      {c.caughtAs !== null && (
                        <div className="text-xs text-slate-400">{c.from === null ? `from the same ${c.caughtAs}` : `caught as ${c.caughtAs}`}</div>
                      )}
                    </td>
                    <td className="py-2 pr-2">{c.milestone}</td>
                    <td className="py-2 text-slate-400 whitespace-nowrap">{c.pid}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            <p className="text-xs text-slate-400">{countsText(draft)}</p>
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                data-testid="resync-commit"
                onClick={() => onCommit(draft.changes)}
                disabled={busy !== null}
                className="px-2 py-1 bg-indigo-700 hover:bg-indigo-600 disabled:opacity-50 text-white text-xs rounded transition-colors"
              >
                {busy === 'commit' ? 'Storing...' : `Commit ${changesText(draft.changes.length)}`}
              </button>
              <button type="button" data-testid="resync-cancel" onClick={onCancel} disabled={busy !== null} className={BUTTON}>Cancel</button>
            </div>
          </div>
        )}
      </div>
    </>
  )
}

function ResyncPanel({ apiUrl, pos, idle }: { apiUrl: string; pos: number; idle: boolean }): JSX.Element {
  const [shown, setShown] = useState(NOTHING)
  const [busy, setBusy] = useState<'read' | 'commit' | null>(null)

  const read = async (): Promise<void> => {
    setBusy('read')
    setShown(NOTHING)
    setShown(await outcome(api.getResync(apiUrl, pos), false))
    setBusy(null)
  }

  const commit = async (reviewed: ResyncChange[]): Promise<void> => {
    setBusy('commit')
    setShown((s) => ({ ...s, message: null }))
    setShown(await outcome(api.commitResync(apiUrl, pos, reviewed), true))
    setBusy(null)
  }

  return <ResyncView idle={idle} busy={busy} shown={shown} onRead={() => void read()} onCommit={(reviewed) => void commit(reviewed)} onCancel={() => setShown(NOTHING)} />
}

export function ResyncTab(): JSX.Element {
  const { config, signalR } = useAppContext()
  const apiUrl = config?.apiUrl ?? ''
  const [state, setState] = useState<BotDashboardState | null>(null)
  const [files, setFiles] = useState<Record<number, string> | null>(null)
  const [failed, setFailed] = useState(false)
  const [picked, setPicked] = useState<number | null>(null)

  useEffect(() => {
    if (!apiUrl) return
    api.getDashboardState(apiUrl)
      .then((r) => {
        if (!r.ok) throw new Error(`Server returned ${r.status} for the bots`)
        return r.json()
      })
      .then((data: BotDashboardState) => setState(data))
      .catch((err) => {
        console.error('Failed to load the bots:', err)
        setFailed(true)
      })
  }, [apiUrl])

  useEffect(() => {
    if (!signalR) return
    return signalR.onDashboardState((data: BotDashboardState) => setState(data))
  }, [signalR])

  const positions = state && Object.keys(state).join(',')
  useEffect(() => {
    if (!apiUrl || positions === null) return
    let current = true
    Promise.all(positions.split(',').filter(Boolean).map(async (pos): Promise<[string, string][]> => {
      const r = await api.getBotMilestones(apiUrl, Number(pos))
      if (r.status === 404) return []
      if (!r.ok) throw new Error(`Server returned ${r.status} for the game file of bot ${pos}`)
      return [[pos, (await r.json() as BotMilestones).gameFileName]]
    }))
      .then((read) => { if (current) setFiles(Object.fromEntries(read.flat())) })
      .catch((err) => {
        console.error('Failed to load the game files:', err)
        if (current) setFailed(true)
      })
    return () => { current = false }
  }, [apiUrl, positions])

  if (failed) return <p className="p-3 text-red-400 text-sm">The bot list could not be read. Press ↻ to try again.</p>
  if (!state || !files) return <p className="p-3 text-slate-500 text-sm">Loading...</p>
  const bots = botList(state, files)
  if (bots.length === 0) return <p className="p-3 text-slate-500 text-sm">No active bot. Launch one in Bot Control.</p>
  const bot = bots.find((b) => b.pos === picked) ?? bots[0]

  return (
    <div className="p-3 flex flex-wrap items-center gap-2">
      <select data-testid="resync-bot" aria-label="Bot" value={bot.pos} onChange={(e) => setPicked(Number(e.target.value))} className={`${SELECT} max-w-full`}>
        {bots.map((b) => <option key={b.pos} value={b.pos}>{b.label}</option>)}
      </select>
      {/* The key throws the draft, and a late answer, away with the bot or when a hunt starts. */}
      <ResyncPanel key={`${bot.pos}-${bot.idle}`} apiUrl={apiUrl} pos={bot.pos} idle={bot.idle} />
    </div>
  )
}
