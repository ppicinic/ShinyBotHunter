import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it, vi } from 'vitest'
import type { EmulatorState, ResyncChange, ResyncDraft } from '../../types/api'
import { botList, outcome, ResyncView } from './ResyncTab'

const LINOONE: ResyncChange = { from: 'Zigzagoon', to: 'Linoone', caughtAs: null, milestone: 'Route 102', pid: '3FA10C22' }
const GARDEVOIR: ResyncChange = { from: 'Kirlia', to: 'Gardevoir', caughtAs: 'Ralts', milestone: 'Route 102', pid: '91D204BE' }
const NINJASK: ResyncChange = { from: 'Nincada', to: 'Ninjask', caughtAs: null, milestone: 'Route 116', pid: '0B77E3A9' }
const SHEDINJA: ResyncChange = { from: null, to: 'Shedinja', caughtAs: 'Nincada', milestone: 'Route 116', pid: '0B77E3A9' }
const FOUR = [LINOONE, GARDEVOIR, NINJASK, SHEDINJA]

function draftOf(changes: ResyncChange[], stored = false): ResyncDraft {
  return { changes, matching: 41, notFound: 2, stored }
}

function answer(draft: ResyncDraft): Promise<Response> {
  return Promise.resolve(new Response(JSON.stringify(draft)))
}

function view(draft: ResyncDraft | null, idle = true, busy: 'read' | 'commit' | null = null, message: string | null = null): string {
  const nothing = (): void => undefined
  return renderToStaticMarkup(createElement(ResyncView, { idle, busy, shown: { draft, message, isError: false }, onRead: nothing, onCommit: nothing, onCancel: nothing }))
}

describe('the bot list', () => {
  function bot(eventState: string): EmulatorState {
    return { name: 'Bot', eventState, gameFlavor: 'RS' }
  }

  it('is in position order, named by game file, without an entry that has no bot', () => {
    const list = botList({ 10: bot('None'), 2: bot('None'), 3: bot('Running') }, { 2: '2-Sapphire-Main', 10: '1-Ruby-Main' })

    expect(list.map((b) => b.label)).toEqual(['Bot 2: 2-Sapphire-Main', 'Bot 10: 1-Ruby-Main'])
  })

  it('is idle when the bot is, or its hunt waits or is complete', () => {
    const list = botList({ 0: bot('None'), 1: bot('Waiting'), 2: bot('Complete'), 3: bot('Running') }, { 0: 'a', 1: 'b', 2: 'c', 3: 'd' })

    expect(list.map((b) => b.idle)).toEqual([true, true, true, false])
  })
})

describe('outcome', () => {
  it('of a read is its draft', async () => {
    expect(await outcome(answer(draftOf(FOUR)), false)).toEqual({ draft: draftOf(FOUR), message: null, isError: false })
  })

  it('of a stored commit is the count, with the draft gone', async () => {
    expect(await outcome(answer(draftOf(FOUR, true)), true)).toEqual({ draft: null, message: 'Stored 4 changes.', isError: false })
    expect((await outcome(answer(draftOf([LINOONE], true)), true)).message).toBe('Stored 1 change.')
  })

  it('of a commit whose changes differ is the new draft and says nothing was stored', async () => {
    expect(await outcome(answer(draftOf([LINOONE])), true)).toEqual({
      draft: draftOf([LINOONE]),
      message: 'Nothing was stored: the changes are no longer the same. This is the new draft.',
      isError: true
    })
  })

  it.each([false, true])('of a refusal is its text and no draft (commit: %s)', async (commit) => {
    const refusal = new Response('A hunt is running on this bot. Resync works when it waits for Resume or is stopped.', { status: 400 })

    expect(await outcome(Promise.resolve(refusal), commit))
      .toEqual({ draft: null, message: 'A hunt is running on this bot. Resync works when it waits for Resume or is stopped.', isError: true })
  })

  it.each([
    [false, 'The bot could not read the game. Press Resync to try again.'],
    [true, 'The commit stopped before it was done. Press Resync to see what is left.']
  ])('of a failure with no reason says what to press (commit: %s)', async (commit, message) => {
    const logged = vi.spyOn(console, 'error').mockImplementation(() => undefined)

    expect(await outcome(Promise.resolve(new Response(null, { status: 500 })), commit)).toEqual({ draft: null, message, isError: true })
    expect(await outcome(Promise.reject(new Error('connection refused')), commit)).toEqual({ draft: null, message, isError: true })
    expect(logged).toHaveBeenCalledOnce()
    logged.mockRestore()
  })
})

describe('the draft', () => {
  it('lists each change, what it was caught as, and the counts', () => {
    const html = view(draftOf(FOUR))

    expect(html).toMatch(/Zigzagoon → Linoone<\/td>/)
    expect(html).toMatch(/Kirlia → Gardevoir<div[^>]*>caught as Ralts<\/div>/)
    expect(html).toMatch(/New<\/span>Shedinja<div[^>]*>from the same Nincada<\/div>/)
    expect(html).toContain('41 already match. 2 not found in the party or boxes: left alone.')
    expect(html).toContain('Commit 4 changes')
    expect(html).toContain('Save your game first.')
  })

  it('counts one change and one match in the singular', () => {
    const html = view({ ...draftOf([LINOONE]), matching: 1 })

    expect([html.includes('Commit 1 change<'), html.includes('1 already matches.')]).toEqual([true, true])
  })

  it('with no changes says so, with neither Commit nor Cancel', () => {
    const html = view(draftOf([]))

    expect(html).toContain('No changes. 41 already match. 2 not found in the party or boxes: left alone.')
    expect([html.includes('resync-commit'), html.includes('resync-cancel'), html.includes('Save your game first.')]).toEqual([false, false, false])
  })

  it('stands under the message of a commit that stored nothing', () => {
    const html = view(draftOf([LINOONE]), true, null, 'Nothing was stored')

    expect(html.indexOf('Nothing was stored')).toBeGreaterThan(-1)
    expect(html.indexOf('Nothing was stored')).toBeLessThan(html.indexOf('Zigzagoon'))
  })

  it('turns all three buttons off while it is stored', () => {
    const html = view(draftOf(FOUR), true, 'commit')

    expect(html).toContain('Storing...')
    expect(html.match(/<button/g)).toHaveLength(3)
    expect(html.match(/disabled=""/g)).toHaveLength(3)
  })
})

describe('the Resync button', () => {
  it('is off while a hunt is running, and says why', () => {
    const html = view(null, false)

    expect(html).toContain('A hunt is running on this bot. Resync works when it waits for Resume or is stopped.')
    expect(html).toMatch(/<button[^>]*disabled=""[^>]*>Resync<\/button>/)
  })

  it('is off and reads Reading... while the game is read', () => {
    expect(view(null, true, 'read')).toMatch(/<button[^>]*disabled=""[^>]*>Reading...<\/button>/)
  })

  it('is on when the bot is idle', () => {
    expect(view(null)).not.toContain('disabled=""')
  })
})
