import type { Dispatch, SetStateAction } from 'react'
import type { GameRomInfo, PhaseInfo } from '../../types/api'

export function toggleFile(gameFiles: string[], handle: string, on: boolean): string[] {
  const others = gameFiles.filter((f) => f !== handle)
  return on ? [...others, handle] : others
}

export function MilestoneGameFilesSection({ form, setForm, gameRoms }: {
  form: PhaseInfo
  setForm: Dispatch<SetStateAction<PhaseInfo | null>>
  gameRoms: GameRomInfo[]
}): JSX.Element {
  return (
    <div className="pt-3 space-y-1">
      <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-400">Game files</h3>
      <div className="flex flex-wrap gap-x-3 gap-y-1">
        {gameRoms.map((rom) => (
          <label key={rom.handle} className="flex items-center gap-1.5 text-xs text-slate-300">
            <input
              type="checkbox"
              checked={form.gameFiles.includes(rom.handle)}
              onChange={(e) => setForm((prev) => prev && { ...prev, gameFiles: toggleFile(prev.gameFiles, rom.handle, e.target.checked) })}
              className="accent-indigo-500"
            />
            {rom.handle}
          </label>
        ))}
      </div>
      <p className="text-xs text-slate-500">None ticked: offered on every game file.</p>
      <label className="flex items-center gap-1.5 text-xs text-slate-300">
        <input
          type="checkbox"
          checked={form.archived}
          onChange={(e) => setForm((prev) => prev && { ...prev, archived: e.target.checked })}
          className="accent-indigo-500"
        />
        Archived: hide from the launch form
      </label>
    </div>
  )
}
