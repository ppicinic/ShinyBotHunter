import { useEffect, useState } from 'react'
import type { Dispatch, MutableRefObject, SetStateAction } from 'react'
import * as api from '../../services/apiClient'
import type { IpcSignalRService } from '../../services/ipcSignalRService'
import type { BotDashboardState, EncounterType, LocationOption, MilestoneAnchor, PhaseInfo, TreeOption } from '../../types/api'
import { ROD_ENCOUNTER_TYPES } from './actionSchema'

export const NO_FISHING_SPOT = 'No fishing spot: Run is refused until one is set.'

type AnchorHow = 'leftRight' | 'upDown' | 'spin'

export function editorFishing(game: string, location: LocationOption | undefined): EncounterType | undefined {
  return game === 'HGSS' && location ? ROD_ENCOUNTER_TYPES[location.modality] : undefined
}

export function anchorRequest(how: AnchorHow, range: number, fishing: EncounterType | undefined): { type: EncounterType; xRange: number; yRange: number } {
  if (fishing) return { type: fishing, xRange: 0, yRange: 0 }
  if (how === 'leftRight') return { type: 'Run', xRange: range, yRange: 0 }
  if (how === 'upDown') return { type: 'Run', xRange: 0, yRange: range }
  return { type: 'Spin', xRange: 0, yRange: 0 }
}

export function botsOf(state: BotDashboardState, game: string): { pos: number; name: string }[] {
  return Object.entries(state)
    .filter(([, s]) => s.gameFlavor === game)
    .map(([pos, s]) => ({ pos: Number(pos), name: s.name }))
    .sort((a, b) => a.pos - b.pos)
}

export function useMilestoneAnchor({ apiUrl, signalR, selectedGame, selectedPhase, form, openForm, setForm, location, isNewPhase, showFeedback }: {
  apiUrl: string
  signalR: IpcSignalRService | null
  selectedGame: string
  selectedPhase: string
  form: PhaseInfo | null
  openForm: MutableRefObject<PhaseInfo | null>
  setForm: Dispatch<SetStateAction<PhaseInfo | null>>
  location: LocationOption | undefined
  isNewPhase: boolean
  showFeedback: (msg: string, isError?: boolean) => void
}) {
  // The Anchor section. Set, Pick and Clear are disabled while a Save or one of them is in flight and Save while any of them
  // is, so none lands between a Save's read and write of the milestone, and one Pick or Clear runs at a time, since
  // SetTreeAsync reads the choices, awaits Mongo and writes them back (PhaseInfoService's phaseInfos comment).
  const [bots, setBots] = useState<BotDashboardState>({})
  const [anchorBot, setAnchorBot] = useState('')
  const [anchorHow, setAnchorHow] = useState<AnchorHow>('leftRight')
  const [anchorRange, setAnchorRange] = useState(3)
  const [anchoring, setAnchoring] = useState(false)
  const [treeList, setTreeList] = useState<{ gameFileName: string; trees: TreeOption[] } | null>(null)
  const [anchorMsg, setAnchorMsg] = useState<{ msg: string; isError: boolean } | null>(null)
  const fishing = editorFishing(selectedGame, location)

  useEffect(() => {
    if (!apiUrl) return
    api.getDashboardState(apiUrl)
      .then((r) => {
        if (!r.ok) throw new Error(`Server returned ${r.status} for the bots`)
        return r.json()
      })
      .then((data: BotDashboardState) => setBots(data))
      .catch((err) => showFeedback(err instanceof Error ? err.message : 'Failed to load the bots', true))
  }, [apiUrl])

  useEffect(() => {
    if (!signalR) return
    return signalR.onDashboardState((state: BotDashboardState) => setBots(state))
  }, [signalR])

  // Set and Clear save at once and change only form.anchor, so unsaved edits stay; applied only while the same milestone is open.
  const handleAnchor = async (pos: number | null, hasSpot: boolean): Promise<void> => {
    const game = selectedGame
    const name = selectedPhase
    const { type, xRange, yRange } = anchorRequest(anchorHow, anchorRange, fishing)
    const stillOpen = (): boolean => !!openForm.current && openForm.current.gameName === game && openForm.current.name === name
    setAnchoring(true)
    setAnchorMsg(null)
    try {
      const r = pos !== null
        ? await api.setAnchor(apiUrl, game, name, pos, type, xRange, yRange)
        : await api.clearAnchor(apiUrl, game, name)
      if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
      const anchor = pos !== null ? await r.json() as MilestoneAnchor : null
      if (!stillOpen()) return
      setForm((prev) => prev && { ...prev, anchor })
      setAnchorMsg({
        msg: pos !== null
          ? `Saved. Read from bot #${pos}; nothing was pressed.`
          : hasSpot ? 'Cleared. The generated spot is used again.'
            : fishing ? `Cleared. ${NO_FISHING_SPOT}` : 'Cleared. Hunted where the bot stands.',
        isError: false
      })
    } catch (err) {
      if (stillOpen()) setAnchorMsg({ msg: err instanceof Error ? err.message : 'Failed to save the anchor', isError: true })
    } finally {
      setAnchoring(false)
    }
  }

  // Pick and Clear save the file's tree at once and change only form.trees, as handleAnchor changes form.anchor.
  const handleTree = async (gameFile: string, tree: number | null): Promise<void> => {
    const game = selectedGame
    const name = selectedPhase
    const stillOpen = (): boolean => !!openForm.current && openForm.current.gameName === game && openForm.current.name === name
    setAnchoring(true)
    setAnchorMsg(null)
    try {
      const r = tree !== null
        ? await api.pickTree(apiUrl, game, name, gameFile, tree)
        : await api.clearTree(apiUrl, game, name, gameFile)
      if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
      if (!stillOpen()) return
      setForm((prev) => prev && {
        ...prev,
        trees: [...(prev.trees ?? []).filter((c) => c.gameFile !== gameFile), ...(tree !== null ? [{ gameFile, tree }] : [])]
      })
      setAnchorMsg({
        msg: tree !== null ? `Saved. Tree ${tree + 1} for ${gameFile}.` : `Cleared. ${gameFile} headbutts the tree its bot is facing at Start.`,
        isError: false
      })
    } catch (err) {
      if (stillOpen()) setAnchorMsg({ msg: err instanceof Error ? err.message : 'Failed to save the tree', isError: true })
    } finally {
      setAnchoring(false)
    }
  }

  const gameBots = botsOf(bots, selectedGame)
  // A bot that has closed since it was chosen is no longer offered.
  const botChoice = gameBots.some((b) => String(b.pos) === anchorBot) ? anchorBot : ''
  const headbutt = !isNewPhase && location?.modality === 'Headbutt'
  const treeLocation = form?.location

  // At a headbutt location, the chosen bot's trees, read again for each milestone, location and bot; a slow answer for
  // an earlier choice is dropped.
  useEffect(() => {
    setTreeList(null)
    if (!apiUrl || !headbutt || botChoice === '') return
    let current = true
    setAnchorMsg(null)
    api.getTrees(apiUrl, selectedGame, selectedPhase, Number(botChoice))
      .then(async (r) => {
        if (!r.ok) throw new Error((await r.text()) || `Server returned ${r.status}`)
        return r.json() as Promise<{ gameFileName: string; trees: TreeOption[] }>
      })
      .then((data: { gameFileName: string; trees: TreeOption[] }) => { if (current) setTreeList(data) })
      .catch((err) => { if (current) setAnchorMsg({ msg: err instanceof Error ? err.message : 'Failed to read the trees', isError: true }) })
    return () => { current = false }
  }, [apiUrl, selectedGame, selectedPhase, treeLocation, headbutt, botChoice])
  // The file's choice, marked in the list; every other stored choice gets its own Clear, so it can be cleared without its bot.
  const chosenHere = treeList ? form?.trees?.find((c) => c.gameFile === treeList.gameFileName)?.tree : undefined
  const unlisted = (form?.trees ?? []).filter((c) => c.gameFile !== treeList?.gameFileName || !treeList.trees.some((t) => t.tree === c.tree))

  return {
    setAnchorBot, anchorHow, setAnchorHow, anchorRange, setAnchorRange, anchoring, treeList, anchorMsg, setAnchorMsg,
    handleAnchor, handleTree, gameBots, botChoice, headbutt, fishing, chosenHere, unlisted
  }
}
