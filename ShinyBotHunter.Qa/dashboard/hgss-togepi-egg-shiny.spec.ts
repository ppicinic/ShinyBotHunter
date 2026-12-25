import { expect, test, type Page } from '@playwright/test'
import { backendLines, dashboardState, discordGet, mongo, psql, readMemory, readU16, readU32, runMacro, settings, shotAll, step, waitForLine, writeU8 } from './driver'
import { recordsInSave } from './dppt-starter'
import { decodeMon, MON_SIZE, rewritePid, shinyPidKeepingLow, type Mon } from './egg-pid'
import { Y_ADDR } from './headbutt'
import { assertLocalStores, cancelBot, launchHgss, saveOf, shutdown, stageCopy, startFrame, teardown, type Frame } from './milestones'
import { discordMode } from './rs-training'
import { crashLine, hex8, MINUTE, readPartyCount, readSaveCounter, readTile, SAVED, slotAddr } from './static'

const ROM = 'HG-TogepiShiny'
const ACTION = 'HGSS Togepi Egg'
const PHASE = 'Togepi Egg'
const SPECIES = 175
const EGG_SLOT = 5
const ANCHOR_ADDR = 0x21d4158
const START = { map: 157, x: 6, y: 9, facing: 'up' }
const OFF_START = { map: 157, x: 6, y: 10, facing: 'down' }

// The trainer ID, u16 at [[anchor] + 0x0C] + 0x84 (HgssPrimoEggEvent's SaveDataOffset and TrainerIdOffset).
const readTrainerId = async (): Promise<number> => readU16((await readU32((await readU32(ANCHOR_ADDR)) + 0x0c)) + 0x84)
const show = (m: Mon): string => JSON.stringify({ ...m, pid: hex8(m.pid), ivWord: hex8(m.ivWord) })
const caughtFilter = `{ Phase: '${PHASE}', GameFileName: '${ROM}' }`
const noCrash = {
  failOn: (log: string[]): void => {
    const crashed = crashLine(log)
    if (crashed) throw new Error(`the event crashed: ${crashed}`)
  }
}

test('HGSS Togepi Egg shiny: one tile off the start, the walk and save, the egg\'s PID rewritten, the hatch, alert, catch, Complete, save', async () => {
  test.setTimeout(45 * MINUTE)
  const frame: Frame = { backend: null, app: null }
  const { pg, channel } = settings()
  assertLocalStores()
  stageCopy(ROM, { rom: 'SS-Togepi.nds', save: 'hgss.qa-togepi' })
  try {
    const caughtBefore = mongo(`db.CaughtPokemon.countDocuments(${caughtFilter})`) as number
    step(`${caughtBefore} matching CaughtPokemon documents before the run`)
    const admin = await startFrame(frame)
    expect(await discordMode(), 'the backend is not logged in to Discord, so the alert cannot be read').toBe(true)
    const pages: Record<string, Page> = { admin }

    const card = await launchHgss(admin, ROM)
    expect(await readTile(), 'not the save\'s start tile').toEqual(START)
    const trainerId = await readTrainerId()
    const counter = await readSaveCounter()
    step(`${ROM}: trainer ID ${trainerId}, save counter ${counter}`)
    await runMacro(`M.Down.${OFF_START.y}.${Y_ADDR}`)
    expect(await readTile(), 'the step down from the start tile did not land').toEqual(OFF_START)
    await shotAll('01-off-start', pages)

    const picker = card.getByRole('button', { name: ACTION, exact: true })
    await picker.click()
    await card.getByTestId('param-PhaseName').locator('select').selectOption(PHASE)
    const runStart = new Date().toISOString()
    await card.getByRole('button', { name: 'Run', exact: true }).click()
    await expect(picker).toHaveCount(0, { timeout: 30_000 })
    step(`${ACTION} started at ${runStart}`)

    const atLine = await waitForLine(/\[TogepiEgg\] (Already at|At map=)/, 1, 2 * MINUTE, noCrash)
    expect(atLine, 'the start line').toContain('[TogepiEgg] At map=157 (6,10) facing=Down; going to the start tile (6,9) and saving so soft resets return here.')
    const anchorSave = SAVED.exec(await waitForLine(SAVED, 1, 2 * MINUTE, noCrash))!.slice(1).map(Number)
    expect(anchorSave, 'the save line: the start tile and the counter').toEqual([START.map, START.x, START.y, counter + 1])
    expect(await readTile(), 'not on the start tile after the save').toEqual(START)
    await shotAll('02-saved-at-start', pages)

    // The egg is in slot 6 about 44 s before the receive macro returns and the event reads it (press-readings R1).
    await waitForLine(/\[TogepiEgg\] State: ReceivingEgg/, 1, MINUTE, noCrash)
    await expect.poll(readPartyCount, { message: 'the party never reached 6', timeout: MINUTE, intervals: [50] }).toBe(6)
    const eggAddr = await slotAddr(EGG_SLOT)
    let old: Buffer = Buffer.alloc(0)
    await expect.poll(async () => {
      old = await readMemory(eggAddr, MON_SIZE)
      const m = decodeMon(old)
      return m.checksumValid && m.species === SPECIES && m.isEgg
    }, { message: 'slot 6 is not a Togepi egg', timeout: 10_000, intervals: [50] }).toBe(true)
    const egg = decodeMon(old)
    step(`slot 6 as given: ${show(egg)}`)
    expect(egg.tid, 'the egg\'s own TID is not the trainer ID').toBe(trainerId)

    const newPid = shinyPidKeepingLow(egg.pid, egg.tid, egg.sid)
    const rewritten = rewritePid(old, newPid)
    const check = decodeMon(rewritten)
    step(`slot 6 rewritten: ${show(check)}`)
    expect([check.checksumValid, check.isShiny, check.species, check.isEgg, check.ivWord], 'the rewritten record')
      .toEqual([true, true, SPECIES, true, egg.ivWord])
    const differing = [...rewritten.keys()].filter((i) => rewritten[i] !== old[i])
    await Promise.all(differing.map((i) => writeU8(eggAddr + i, rewritten[i])))
    expect((await readMemory(eggAddr, MON_SIZE)).equals(rewritten), 'slot 6 does not read back as written').toBe(true)
    step(`PID ${hex8(egg.pid)} -> ${hex8(newPid)}: ${differing.length} bytes written`)

    const eggLine = await waitForLine(/\[TogepiEgg\] Egg in party slot/, 1, 2 * MINUTE, noCrash)
    if (eggLine.includes(`pid=${hex8(egg.pid)}`)) throw new Error('the event read the egg\'s PID as given: the rewrite was undone or came too late; rerun')
    expect(eggLine, 'the event did not read the rewritten egg').toContain(`[TogepiEgg] Egg in party slot 6, pid=${hex8(newPid)}`)

    const hatchLine = await waitForLine(/\[EggHatch\] slot \d+: /, 1, 25 * MINUTE, noCrash)
    expect(hatchLine, 'not the shiny Togepi').toContain(`[EggHatch] slot 6: Togepi (species ${SPECIES}), pid ${hex8(newPid)}`)
    expect(await waitForLine(/\[TogepiEgg\] Hatched /, 1, MINUTE, noCrash), 'the hatched line').toMatch(/\[TogepiEgg\] Hatched Togepi, shinyValue=\d+, shiny=True/)
    await waitForLine(/\[TogepiEgg\] Shiny Togepi\. Saving\./, 1, MINUTE, noCrash)
    await shotAll('03-hatched', pages)

    await expect.poll(async () => (await dashboardState())?.eventState,
      { message: 'the event is not Complete', timeout: 2 * MINUTE, intervals: [2000] }).toBe('Complete')
    const shinySave = await readSaveCounter()
    step(`save counter after the shiny's save: ${shinySave} (the start tile's save ${anchorSave[3]})`)
    expect(shinySave, 'the shiny\'s save did not raise the save counter by one').toBe(anchorSave[3] + 1)
    await shotAll('04-complete', pages)

    const alerts = async (): Promise<string[]> => {
      const messages = (await discordGet(`channels/${channel}/messages?limit=20`)) as { timestamp: string; embeds?: { title?: string }[] }[]
      const titles = messages.filter((m) => Date.parse(m.timestamp) > Date.parse(runStart)).map((m) => m.embeds?.[0]?.title ?? '')
      step(`Discord embed titles since the Run: ${JSON.stringify(titles)}`)
      return titles.filter((t) => t.includes(`Shiny Togepi found on ${ROM}!`))
    }
    await expect.poll(async () => (await alerts()).length, { message: `no "Shiny Togepi found on ${ROM}!" alert since the Run`, timeout: MINUTE, intervals: [5000] })
      .toBeGreaterThan(0)

    const findCaught = (): { count: number; last: { PID: number; Species: number; IsShiny: boolean } } => mongo(`(() => {
      const d = db.CaughtPokemon.find(${caughtFilter}).toArray()
      return { count: d.length, last: d.at(-1)?.Pokemon }
    })()`)
    await expect.poll(() => findCaught().count, { message: 'no new CaughtPokemon document', timeout: MINUTE, intervals: [2000] }).toBe(caughtBefore + 1)
    const caught = findCaught().last
    expect([hex8(Number(caught.PID)), caught.Species, caught.IsShiny], 'the CaughtPokemon').toEqual([hex8(newPid), SPECIES, true])

    await cancelBot(card)
    await shotAll('05-cancelled', pages)
    await shutdown(frame, admin)

    const rows = psql(pg, `SELECT "PID","Species","IsShiny","GameFileName" FROM encounters WHERE "Milestone"='${PHASE}' AND "Timestamp" >= '${runStart}'`)
    step(`encounter rows since the Run: ${rows.join(' ; ')}`)
    expect(rows.map((r) => { const [pid, species, shiny, file] = r.split('|'); return [hex8(Number(pid)), species, shiny, file] }), 'the encounter rows')
      .toEqual([[hex8(newPid), String(SPECIES), 't', ROM]])
    expect(recordsInSave(saveOf(ROM), hex8(newPid), SPECIES), 'no Togepi with the new PID in the copy\'s SaveRAM').toBeGreaterThan(0)
    expect(backendLines(/stall|crashed/i), 'a stall or crash line in backend.log').toEqual([])
  } finally {
    await teardown(frame)
  }
})
