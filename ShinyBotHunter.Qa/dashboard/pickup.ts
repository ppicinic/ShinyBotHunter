// The pieces the hgss-pickup scenarios share (#278, #289): the [Pickup] lines HgssPickupTakeEvent.TakeAsync logs on every
// visit, the party read from RAM, the Wild Encounter form and the decision windows. The regexes change together with
// those lines, so they live here once; the HGSS frame (launch, cancel, teardown) stays copied in
// each spec, as the other specs do.
import { expect, type Locator } from '@playwright/test'
import { apiHawk, readMemory } from './driver'
import { decodeMon, MON_SIZE } from './egg-pid'

// ABILITY_PICKUP, include/constants/abilities.h.
export const ABILITY_PICKUP = 53
// The party, from the anchor: count at -0x23F44, records of 0xEC bytes from -0x23F40 (the Primo specs' offsets).
const ANCHOR_ADDR = 0x21d4158
const PARTY_COUNT_OFFSET = -0x23f44
const PARTY_OFFSET = -0x23f40
const PARTY_RETRY_FRAMES = 120

// Every visit writes it at the party list, the first visit included; a heal decision makes no visit, its later return
// decision does.
export const PICKUP_HELD = /\[Pickup\] held (\d+) of (\d+) pickup members; (take|nothing to take)/
// One per take, the slot 1-based.
export const PICKUP_TOOK = /\[Pickup\] took item (\d+) from slot (\d+) \((.*)\)/
// Every visit's end: after the field-free wait that follows CANCEL, before the post-visit party read.
export const PICKUP_TRIP = /\[Pickup\] trip took (\d+) ms/
// The still-holds stop and the stale stops. Matched up to "Pickup: " so the é of the still-holds sentence, which
// backend.log (the redirected console) may not carry, cannot hide it.
export const PICKUP_STOP = /\[Pickup\] Pickup: /

export type Held = { held: number; members: number; take: boolean }
export function parseHeld(line: string): Held | null {
  const m = PICKUP_HELD.exec(line)
  return m ? { held: Number(m[1]), members: Number(m[2]), take: m[3] === 'take' } : null
}

export type Took = { item: number; slot: number; name: string }
export function parseTook(line: string): Took | null {
  const m = PICKUP_TOOK.exec(line)
  return m ? { item: Number(m[1]), slot: Number(m[2]), name: m[3] } : null
}

export function parseTrip(line: string): number | null {
  const m = PICKUP_TRIP.exec(line)
  return m ? Number(m[1]) : null
}

export type PartyMon = { slot: number; species: number; ability: number; heldItem: number }
/** The party from RAM through egg-pid.ts's decodeMon, slots 1-based; fails when no frame has a valid party, naming the slots. */
export async function readPartyRam(): Promise<PartyMon[]> {
  // The game decrypts a record in place on some frames, so ApiHawk reads the whole party in one frame and retries on the next.
  const body = Buffer.alloc(30)
  body.writeUInt8(4, 0)
  body.writeUInt32LE(ANCHOR_ADDR, 1)
  body.writeInt32LE(PARTY_COUNT_OFFSET, 9)
  body.writeInt32LE(PARTY_OFFSET, 13)
  body.writeInt32LE(MON_SIZE, 17)
  body.writeInt32LE(MON_SIZE, 21)
  body.writeUInt8(6, 25)
  body.writeUInt16LE(PARTY_RETRY_FRAMES, 26)
  const answer = await apiHawk(body)
  if (answer.length !== 1 + answer[0] * MON_SIZE) {
    const anchor = await readMemory(ANCHOR_ADDR, 4)
    const base = anchor.length === 4 ? anchor.readUInt32LE(0) : 0
    const count = (await readMemory((base + PARTY_COUNT_OFFSET) >>> 0, 1))[0]
    const records = await readMemory((base + PARTY_OFFSET) >>> 0, 6 * MON_SIZE)
    const bad: string[] = []
    for (let i = 0; i < Math.min(count, 6); i++) {
      const record = records.subarray(i * MON_SIZE, (i + 1) * MON_SIZE)
      if (record.length < MON_SIZE) bad.push(`slot ${i + 1} is short (${record.length} bytes)`)
      else if (!decodeMon(record).checksumValid) bad.push(`slot ${i + 1} has a bad checksum`)
    }
    const tried = answer.length === 1 && answer[0] === 0xff ? ` in ${PARTY_RETRY_FRAMES} frames` : ''
    const anchorRead = anchor.length === 4 ? `0x${base.toString(16).padStart(8, '0')}` : `short (${anchor.length} bytes)`
    throw new Error(`no valid party from RAM${tried}: ApiHawk answered ${answer.length} bytes (${answer.subarray(0, 16).toString('hex')}); ` +
      `one raw read: anchor ${anchorRead}, count ${count}, ${bad.join(', ') || 'no bad checksum'}`)
  }
  return Array.from({ length: answer[0] }, (_, i) => {
    const mon = decodeMon(answer.subarray(1 + i * MON_SIZE, 1 + (i + 1) * MON_SIZE))
    return { slot: i + 1, species: mon.species, ability: mon.ability, heldItem: mon.heldItem }
  })
}

/** The 1-based slots of the Pickup members holding an item. */
export const pickupHolders = (party: PartyMon[]): number[] =>
  party.filter((m) => m.ability === ABILITY_PICKUP && m.heldItem !== 0).map((m) => m.slot)

/**
 * Fills the open Wild Encounter form: Route 33, ShinyTarget, Run, xRange 3, train Standard, target level 101. Returns
 * the Pickup checkbox's label and whether it is disabled; with `pickup` it fails on a disabled box, naming its label,
 * and ticks it.
 */
export async function fillPickupForm(card: Locator, { pickup }: { pickup: boolean }): Promise<{ label: string; disabled: boolean }> {
  const milestone = card.getByTestId('param-PhaseName').locator('select')
  try {
    await expect(milestone.locator('option[value="Route 33"]')).toBeAttached({ timeout: 30_000 })
  } catch {
    throw new Error('no Route 33 milestone is offered; make it in the Milestone Editor')
  }
  await milestone.selectOption('Route 33')
  await card.getByTestId('param-TargetType').locator('select').selectOption('ShinyTarget')
  await card.getByTestId('param-EncounterType').locator('select').selectOption('Run')
  await card.getByTestId('param-xRange').locator('input').fill('3')
  await card.getByTestId('param-TrainType').locator('select').selectOption('Standard')
  await card.getByTestId('param-TargetLevel').locator('input').fill('101')
  const field = card.getByTestId('param-Pickup')
  const box = field.locator('input[type="checkbox"]')
  await expect(box).toBeAttached({ timeout: 30_000 })
  const label = ((await field.locator('label').textContent()) ?? '').trim()
  const disabled = await box.isDisabled()
  if (pickup) {
    expect(disabled, `the Pickup checkbox is disabled: "${label}"`).toBe(false)
    await box.check()
  }
  return { label, disabled }
}

export type Decision = { held: Held; took: Took[]; tripMs: number; lines: string[] }
/**
 * The decision after each battle in `log` from line `from`: the `[Pickup]` and `[Orchestrator] State:` lines between
 * a `BattleComplete` and the next `Encountering` (a battle during a heal walk stays in the same window), the open last
 * window included. Each window must hold exactly one count line and one `trip took` line; fails with the window's
 * lines otherwise.
 */
export function checkDecisions(log: string[], from: number): Decision[] {
  const windows: string[][] = []
  let current: string[] | null = null
  for (const line of log.slice(from)) {
    if (line.includes('[Orchestrator] State: BattleComplete') && current === null) {
      current = []
      windows.push(current)
    }
    if (current === null) continue
    if (line.includes('[Pickup]') || line.includes('[Orchestrator] State:')) current.push(line)
    if (line.includes('[Orchestrator] State: Encountering')) current = null
  }
  return windows.map((lines, i) => {
    const held = lines.map(parseHeld).filter((h) => h !== null)
    if (held.length !== 1) throw new Error(`decision ${i + 1} has ${held.length} [Pickup] count lines: ${lines.join(' | ')}`)
    const trips = lines.map(parseTrip).filter((ms) => ms !== null)
    if (trips.length !== 1) throw new Error(`decision ${i + 1} has ${trips.length} [Pickup] trip lines: ${lines.join(' | ')}`)
    return { held: held[0], took: lines.map(parseTook).filter((t) => t !== null), tripMs: trips[0], lines }
  })
}
