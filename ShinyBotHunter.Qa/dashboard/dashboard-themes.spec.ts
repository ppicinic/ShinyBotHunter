import { spawnSync } from 'child_process'
import * as fs from 'fs'
import * as http from 'http'
import * as path from 'path'
import { _electron, expect, test, type ElectronApplication, type Page } from '@playwright/test'
import { settle } from './driver'

// No emulator and no backend: a stub answers the two REST calls and the SignalR pushes are sent by hand.
// driver.ts is not imported, because importing it creates an hgss-route33 run folder.
const repoDir = path.resolve(__dirname, '..', '..')
const baseRef = process.env.THEMES_BASE_REF ?? 'origin/main'
const stamp = new Date().toISOString().replace(/[-:]/g, '').replace('T', '-').slice(0, 15)
const runDir = path.join(__dirname, 'qa-runs', `${stamp}-dashboard-themes`)
const THEMES = ['hgss-drift', 'hgss-dusk', 'rs-drift', 'ruby', 'sapphire', 'dp-drift', 'diamond', 'pearl', 'platinum', 'distortion', 'christmas', 'christmas-night']
const WINDOWS = ['recent', 'admin', 'milestone'] as const
const SIZES: Record<string, [number, number]> = { admin: [820, 860], recent: [480, 700], phase: [640, 700] }
const GAME = 'HGSS'
const PHASE = 'Johto Starters and Friends'

function step(message: string): void {
  const line = `${new Date().toISOString()} ${message}`
  console.log(line)
  fs.appendFileSync(path.join(runDir, 'steps.log'), line + '\n')
}

function run(command: string, cwd: string, log: string): void {
  const result = spawnSync(command, { cwd, shell: true, encoding: 'utf8' })
  fs.appendFileSync(path.join(runDir, log), `> ${command}\n${result.stdout}${result.stderr}\n`)
  expect(result.status, `"${command}" in ${cwd} failed; see ${log}`).toBe(0)
}

/** Extracts PokemonDashboard/ at `ref` into runDir/<name> and builds it against the stub. */
function prepare(name: string, ref: string): string {
  const sha = spawnSync('git', ['rev-parse', ref], { cwd: repoDir, encoding: 'utf8' }).stdout.trim()
  step(`${name}: ${ref} is ${sha}`)
  const dir = path.join(runDir, name)
  fs.mkdirSync(dir)
  // Relative tar paths: tar reads a drive letter's colon as a remote host.
  run(`git archive --format=tar -o "${path.join(runDir, name + '.tar')}" ${sha} PokemonDashboard`, repoDir, `${name}-build.log`)
  run(`tar -xf ../${name}.tar`, dir, `${name}-build.log`)
  const dashboard = path.join(dir, 'PokemonDashboard')
  fs.writeFileSync(path.join(dashboard, 'override-config.json'), JSON.stringify({
    apiUrl: 'http://localhost:5099',
    backendUrl: 'http://localhost:5098',
    spritesRootPath: path.join(runDir, 'no-sprites')
  }))
  run('npm ci', dashboard, `${name}-build.log`)
  run('npm run build', dashboard, `${name}-build.log`)
  step(`${name}: built`)
  return dashboard
}

// The stub's data, as the spike's demo3.js: [name, speciesId, formCode, pinned form, has female form, amount, encounters, caught].
const rows: [string, number, string, boolean, boolean, number, number, number][] = [
  ['totodile', 158, 'totodile', false, false, 1, 4211, 1],
  ['meganium', 154, 'meganium;f', true, true, 1, 1830, 0],
  ['pikachu', 25, 'pikachu;f', true, true, 1, 977, 0],
  ['pikachu', 25, 'pikachu', true, true, 1, 1012, 1],
  ['aipom', 190, 'aipom', false, true, 2, 6120, 2],
  ['wailord', 321, 'wailord', false, false, 0, 530, 0]
]
const counts = Object.fromEntries(rows.map(([, id, form, pinned, , , enc, caught]) =>
  [pinned ? form : `#${id}`, { encounters: enc, shinyEncounters: caught, shiniesCaught: caught }]))
counts['meganium;f'].shinyEncounters = 1
const rowCounts = Object.fromEntries(rows.map(([, id, form, pinned, , , , caught]) =>
  [pinned ? form : `#${id}`, { count: caught, caught, fromLater: 0, fromEarlier: 0 }]))
const all = { encounters: rows.reduce((a, r) => a + r[6], 0), shinyEncounters: 4, shiniesCaught: 4 }
const data = { allPokemonCounts: all, pokemonEncounters: counts, phaseEncounters: { [PHASE]: { allPokemonCounts: all, pokemonEncounters: counts, phaseCount: 1337 } }, caughtPokemons: [], rowCounts, latestEncounters: [], gameSpecificResponse: {}, game: GAME }
const phaseInfo = { gameName: GAME, name: PHASE, isStatic: false, pokemon: rows.map(([name, speciesId, formCode, requireSpecificForm, hasFemaleForm, amount]) => ({ name, speciesId, amount, formCode, requireSpecificForm, hasFemaleForm })) }
const mons: [string, boolean][] = [['pikachu', false], ['pikachu;f', true], ['meganium;f', false], ['totodile', false], ['aipom', false], ['wailord', false]]
const encounter = ([formCode, shiny]: [string, boolean], i: number): object => ({
  number: i + 1,
  pokemon: {
    pid: 1000 + i, formCode, name: formCode.replace(';f', ''), isShiny: shiny, gender: formCode.endsWith(';f') ? 2 : 1, level: 5 + i, nature: i,
    shinyValue: shiny ? 3 : 4000 + i, ivHp: 31, ivAtk: 12, ivDef: 20, ivSpAtk: 7, ivSpDef: 31, ivSpe: 15
  }
})

/** Launches one build, opens a milestone and a Recent window by hand, pushes the config and six encounters, opens the Window Layout tab. */
async function launch(dashboard: string, name: string, video: boolean): Promise<[ElectronApplication, Record<string, Page>]> {
  const env: Record<string, string> = { ...(process.env as Record<string, string>), NODE_ENV: 'development' }
  delete env.ELECTRON_RENDERER_URL
  const app = await _electron.launch({
    executablePath: path.join(dashboard, 'node_modules', 'electron', 'dist', 'electron.exe'),
    args: [dashboard, `--user-data-dir=${path.join(runDir, name + '-userdata')}`],
    cwd: dashboard,
    env,
    ...(video ? { recordVideo: { dir: path.join(runDir, 'video'), size: { width: 820, height: 860 } } } : {})
  })
  await settle(6000, 'deferred to a follow-up: poll app.firstWindow() and its load state')
  await app.evaluate(({ BrowserWindow }, queries) => {
    const file = decodeURIComponent(new URL(BrowserWindow.getAllWindows()[0].webContents.getURL()).pathname).replace(/^\//, '')
    for (const query of queries) {
      const win = new BrowserWindow({ width: 640, height: 700, frame: false, webPreferences: { preload: file.replace('renderer/index.html', 'preload/index.js') } })
      win.loadFile(file, { query })
    }
  }, [{ card: 'phase', game: GAME, phase: PHASE }, { card: 'recent' }])
  await settle(3000, 'deferred to a follow-up: poll app.windows() for the card=phase and card=recent windows and their load state')
  await app.evaluate(({ BrowserWindow }, sizes) => BrowserWindow.getAllWindows().forEach((w) => {
    const card = new URL(w.webContents.getURL()).searchParams.get('card') ?? ''
    w.setContentSize(...(sizes[card] as [number, number]))
  }), SIZES)
  const send = (channel: string, payload: object): Promise<void> => app.evaluate(({ BrowserWindow }, { channel, payload }) =>
    BrowserWindow.getAllWindows().forEach((w) => w.webContents.send(channel, payload)), { channel, payload })
  await send('signalr-dashboard-config', { gamePhases: [{ game: GAME, phase: PHASE, gameName: null }], recentEncounterCount: 6, recentWindows: [], pickupGameFiles: [], appearance: null })
  await settle(2500, 'deferred to a follow-up: poll the phase window showing PHASE')
  for (let n = 1; n <= mons.length; n++) {
    await send('signalr-encounters', { response: { ...data, latestEncounters: mons.slice(0, n).map(encounter).reverse() }, game: GAME, phase: PHASE })
    await settle(1000, 'deferred to a follow-up: poll Recent showing n encounter rows')
  }
  const byCard = (card: string): Page => app.windows().find((p) => p.url().includes(`card=${card}`))!
  const pages = { recent: byCard('recent'), admin: byCard('admin'), milestone: byCard('phase') }
  // Not Dashboard Config: A4b adds the Appearance section there, which main does not have.
  await pages.admin.getByRole('button', { name: 'Window Layout', exact: true }).click()
  await settle(1500, 'deferred to a follow-up: poll the Window Layout tab\'s content visible')
  step(`${name}: windows ready`)
  return [app, pages]
}

// --- contrast (WCAG 2.x) -------------------------------------------------------------------------

type Rgb = [number, number, number]
const triplet = (s: string): Rgb => s.trim().split(/\s+/).map(Number) as Rgb
const rgb = (s: string): Rgb => s.match(/[\d.]+/g)!.slice(0, 3).map(Number) as Rgb
const luminance = (c: Rgb): number => {
  const [r, g, b] = c.map((v) => { const s = v / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4 })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}
const ratio = (a: Rgb, b: Rgb): number => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}
const over = (fg: Rgb, alpha: number, bg: Rgb): Rgb => fg.map((v, i) => Math.round(v * alpha + bg[i] * (1 - alpha))) as Rgb
const show = (c: Rgb): string => c.join(' ')
/** Splits at commas outside parentheses. */
const layers = (s: string): string[] => {
  const out = ['']
  let depth = 0
  for (const ch of s) {
    if (ch === ',' && depth === 0) { out.push(''); continue }
    if (ch === '(') depth++
    if (ch === ')') depth--
    out[out.length - 1] += ch
  }
  return out.map((l) => l.trim())
}

const tableRow = (theme: string, pair: string, fg: Rgb, bg: Rgb, limit = ''): string =>
  `| ${theme} | ${pair} | ${show(fg)} | ${show(bg)} | ${ratio(fg, bg).toFixed(2)} | ${limit} |`

const check = (low: string[], theme: string, pair: string, fg: Rgb, bg: Rgb, limit?: number): string => {
  const line = tableRow(theme, pair, fg, bg, limit === undefined ? '' : `at least ${limit}`)
  if (limit !== undefined && !(ratio(fg, bg) >= limit)) low.push(line)
  return line
}

async function accentRows(page: Page, theme: string): Promise<string[]> {
  const vars = await page.evaluate(() => {
    const s = getComputedStyle(document.documentElement)
    return Object.fromEntries(['--ink', '--accent-500', '--accent-600', '--accent-700'].map((v) => [v, s.getPropertyValue(v).trim()]))
  })
  return ['500', '600', '700'].map((shade) => tableRow(theme, `ink on accent-${shade}`, triplet(vars['--ink']), triplet(vars[`--accent-${shade}`])))
}

async function headerRows(pages: Record<string, Page>, theme: string, low: string[]): Promise<string[]> {
  const header = await pages.milestone.evaluate(() => {
    const style = (e: Element | null): CSSStyleDeclaration => getComputedStyle(e!)
    const title = document.querySelector('.card-header-title')!
    const count = document.querySelector('[data-testid="phase-encounter-count"]')!
    const close = style(document.querySelector('.card-header button'))
    const ground = style(document.querySelector('.card-header'))
    return {
      text: {
        title: style(title).color,
        'game name': style(title.previousElementSibling).color,
        label: style(count.parentElement).color,
        'encounter number': style(count).color,
        'shiny count': style(document.querySelector('.card-header .shiny-glow')).color
      },
      close: { color: close.color, opacity: Number(close.opacity) },
      ground: { image: ground.backgroundImage, size: ground.backgroundSize, color: ground.backgroundColor }
    }
  })
  const pill = await pages.admin.evaluate(() => {
    const ground = document.querySelector('.card-header .bg-card-header')!
    return { ground: getComputedStyle(ground).backgroundColor, text: Array.from(ground.querySelectorAll('span:not(.status-dot)'), (e) => getComputedStyle(e).color) }
  })
  expect(pill.text, `${theme}: the connection pill's label and URL`).toHaveLength(2)

  const sizes = layers(header.ground.size)
  const stops = layers(header.ground.image)
    .filter((_, i) => !/\s[1-4]px$/.test(sizes[i] ?? ''))
    .flatMap((layer) => layer.match(/rgba?\([^)]*\)/g) ?? [])
  if (!/^rgba\(.*, 0\)$/.test(header.ground.color)) stops.push(header.ground.color)
  const grounds = [...new Set(stops)].map(rgb)
  expect(grounds.length, `${theme}: header colours read from "${header.ground.image}" and "${header.ground.color}"`).toBeGreaterThan(0)

  const out: string[] = []
  for (const bg of grounds) {
    for (const [pair, color] of Object.entries(header.text)) out.push(check(low, theme, `${pair} on header`, rgb(color), bg, 4.5))
    out.push(check(low, theme, 'close icon at rest on header', over(rgb(header.close.color), header.close.opacity, bg), bg, 3))
  }
  pill.text.forEach((color, i) => out.push(check(low, theme, `pill ${['label', 'URL'][i]} on pill`, rgb(color), rgb(pill.ground), 4.5)))
  return out
}

const CARD_TEXT: Record<string, [pair: string, selector: string, limit?: number][]> = {
  milestone: [
    ['column heading', 'th:nth-child(2)', 4.5],
    ['tracked', 'td .text-slate-500', 4.5],
    ['footer label', '.bg-card-header\\/50 .text-slate-400', 4.5],
    ['progress, complete', 'td.text-green-400'],
    ['missed', 'td .text-red-400']
  ],
  recent: [
    ['level and nature', '.bg-card-border\\/20 .text-slate-400', 4.5],
    ['IV label', '.bg-card-border\\/20 .stat-label', 4.5],
    ['level, shiny row', '.shiny-row .text-slate-400', 4.5],
    ['IV label, shiny row', '.shiny-row .stat-label', 4.5],
    ['shiny name', '.shiny-row .capitalize']
  ]
}

async function cardRows(pages: Record<string, Page>, theme: string, low: string[]): Promise<string[]> {
  const colours = (css: string): string[] => css.match(/rgba?\([^)]*\)/g) ?? []
  const lay = (css: string, bg: Rgb): Rgb => over(rgb(css), Number(css.match(/[\d.]+/g)![3] ?? 1), bg)
  const out: string[] = []
  for (const [w, texts] of Object.entries(CARD_TEXT)) {
    const { card, drawn } = await pages[w].evaluate((selectors) => {
      const root = document.querySelector('.dashboard-card')!
      const style = getComputedStyle(root)
      return {
        card: { image: style.backgroundImage, color: style.backgroundColor, bg: style.getPropertyValue('--card-bg'), glow: getComputedStyle(root, '::before').backgroundImage },
        drawn: selectors.map((selector) => {
          const text = document.querySelector(selector)!
          const tints: string[] = []
          for (let e = text; e !== root; e = e.parentElement!) {
            const { backgroundColor, backgroundImage } = getComputedStyle(e)
            const tint = /, 0\)$/.test(backgroundColor) ? backgroundImage.match(/rgba?\([^)]*\)/)?.[0] : backgroundColor
            if (tint) tints.unshift(tint)
          }
          return { color: getComputedStyle(text).color, tints }
        })
      }
    }, texts.map(([, selector]) => selector))

    const fills = card.image === 'none' ? [card.color].filter((c) => !/, 0\)$/.test(c)) : colours(card.image)
    expect(fills.length, `${theme}, ${w}: card colours read from "${card.image}" and "${card.color}"`).toBeGreaterThan(0)
    const glows = layers(card.glow).flatMap((layer) => colours(layer).slice(0, 1))
    const grounds = [...new Set(fills)].map(rgb).concat(glows.map((glow) => lay(glow, triplet(card.bg))))
    texts.forEach(([pair, , limit], i) => {
      const { color, tints } = drawn[i]
      const tinted = (ground: Rgb): Rgb => tints.reduce((bg, tint) => lay(tint, bg), ground)
      for (const ground of grounds) out.push(check(low, theme, `${pair} on card`, rgb(color), tinted(ground), limit))
      if (glows.length > 1) out.push(check(low, theme, `${pair} on card, glows stacked`, rgb(color), tinted(glows.reduceRight((bg, glow) => lay(glow, bg), triplet(card.bg)))))
    })
  }
  return out
}

// --- animation levels (the Admin Gradients, Snow and Stars settings) -----------------------------

// Each kind: its CSS animation names, run only in high, and the root properties its timer writes in low and medium.
const KINDS = {
  gradients: { css: /^theme-(drift|orbit|breathe)$/, prop: /^--(header-pos|card-fill-pos|card-glow-pos|card-glow-opacity|lights-opacity)$/ },
  snow: { css: /^theme-snow$/, prop: /^--snow-/ },
  stars: { css: /^sprite-twinkle$/, prop: /^--twinkle-/ }
} as const
type Kind = keyof typeof KINDS
type Level = 'off' | 'low' | 'medium' | 'high'
// css: a CSS animation of the kind runs; timer: its root properties are absent, set, or change between two reads;
// hidden: the snow layers or the stars are not drawn (the gradients are always drawn).
type Look = { css: boolean; timer: 'none' | 'set' | 'moving'; hidden: boolean }
const look = (kind: Kind, level: Level): Look => ({
  css: level === 'high',
  timer: level === 'low' || level === 'medium' ? 'moving' : 'none',
  hidden: level === 'off' && kind !== 'gradients'
})

type Motion = { css: string[]; props: Record<string, string>; snow: string[]; stars: string[] }
const motion = (page: Page): Promise<Motion> => page.evaluate(() => {
  const root = document.documentElement
  const sparkle = document.querySelector('.sprite-sparkle')
  return {
    // Includes the pseudo-elements' animations.
    css: [...new Set(document.getAnimations().filter((a) => a.playState === 'running').map((a) => (a as CSSAnimation).animationName))].sort(),
    props: Object.fromEntries(Array.from(root.style).filter((p) => p.startsWith('--')).map((p) => [p, root.style.getPropertyValue(p)])),
    snow: [getComputedStyle(document.body, '::before'), getComputedStyle(document.body, '::after'), getComputedStyle(document.getElementById('root')!, '::after')].map((l) => l.content),
    stars: sparkle ? [getComputedStyle(sparkle, '::before').content, getComputedStyle(sparkle, '::after').content] : []
  }
})

/** Two reads 1.5 s apart, more than the slowest low timer (600 ms), summed up per kind. */
async function looks(page: Page, kinds: Kind[]): Promise<Partial<Record<Kind, Look>>> {
  const a = await motion(page)
  await settle(1500, 'measurement: the interval between two reads')
  const b = await motion(page)
  return Object.fromEntries(kinds.map((kind) => {
    const props = Object.keys(b.props).filter((p) => KINDS[kind].prop.test(p))
    const drawn = kind === 'snow' ? b.snow : kind === 'stars' ? b.stars : []
    return [kind, {
      css: b.css.some((n) => KINDS[kind].css.test(n)),
      timer: props.length === 0 ? 'none' : props.some((p) => a.props[p] !== b.props[p]) ? 'moving' : 'set',
      hidden: drawn.length > 0 && drawn.every((c) => c === 'none')
    }]
  }))
}

// --- the check -----------------------------------------------------------------------------------

test('dashboard themes: Midnight matches the base, every theme, contrast, animation levels, reduced motion', async () => {
  fs.mkdirSync(path.join(runDir, 'no-sprites'), { recursive: true })
  const server = http.createServer((req, res) => {
    res.setHeader('Content-Type', 'application/json')
    if (req.url!.includes('/encounterRate/')) return void res.end('412')
    if (req.url!.startsWith('/api/phaseinfo/')) return void res.end(JSON.stringify({ phaseInfo, rowNames: phaseInfo.pokemon.map((p) => p.name), data, location: null, suggestedLocation: null }))
    res.statusCode = 404
    res.end('{}')
  }).listen(5099)
  let app: ElectronApplication | null = null
  try {
    const base = prepare('base', baseRef)
    const tip = prepare('tip', 'HEAD')

    let pages: Record<string, Page>
    ;[app, pages] = await launch(base, 'base', false)
    for (const w of WINDOWS) await pages[w].screenshot({ path: path.join(runDir, `midnight-${w}-base.png`), animations: 'disabled' })
    const predates = await pages.recent.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--header-title').trim() === '')
    if (predates) step('the base has no --header-title on its root, so it predates the header text feature: the Midnight comparison is logged, not asserted')
    await app.close()
    app = null

    ;[app, pages] = await launch(tip, 'tip', true)
    const mismatched: string[] = []
    for (const w of WINDOWS) {
      const shot = path.join(runDir, `midnight-${w}.png`)
      await pages[w].screenshot({ path: shot, animations: 'disabled' })
      const baseShot = path.join(runDir, `midnight-${w}-base.png`)
      if (fs.readFileSync(shot).equals(fs.readFileSync(baseShot))) fs.rmSync(baseShot)
      else mismatched.push(w)
    }
    step((mismatched.length ? `Midnight differs from the base (both PNGs kept): ${mismatched.join(', ')}` : 'Midnight is byte-equal to the base on all windows') + (predates ? '; not asserted' : ''))

    const low: string[] = []
    const table = ['| Theme | Pair | Foreground | Background | Ratio | Limit |', '|---|---|---|---|---|---|',
      ...(await accentRows(pages.recent, 'midnight')), ...(await headerRows(pages, 'midnight', low)), ...(await cardRows(pages, 'midnight', low))]
    for (const theme of THEMES) {
      for (const w of WINDOWS) await pages[w].evaluate((t) => { document.documentElement.dataset.theme = t }, theme)
      await settle(5000, 'screenshot evidence: the theme\'s animation on screen')
      for (const w of WINDOWS) await pages[w].screenshot({ path: path.join(runDir, `${theme}-${w}.png`) })
      table.push(...(await accentRows(pages.recent, theme)), ...(await headerRows(pages, theme, low)), ...(await cardRows(pages, theme, low)))
      step(`${theme}: screenshots`)
    }
    fs.writeFileSync(path.join(runDir, 'contrast.md'), table.join('\n') + '\n')
    console.log(table.join('\n'))
    expect.soft(low, 'contrast under its limit').toEqual([])

    // The animation levels, set on the root by hand as the theme is: this scenario has no backend to post to.
    // The Admin selectors, the save and the push are checked in dashboard-alive. The sprite folder is empty, so a
    // shiny's sparkle is added to each window by hand for the stars.
    for (const w of WINDOWS) await pages[w].evaluate(() => document.body.insertAdjacentHTML('beforeend', '<div class="sprite-stage"><span class="sprite-sparkle"></span></div>'))
    const ATTRIBUTE = { gradients: 'animGradients', snow: 'animSnow', stars: 'animStars' } as const
    const setLevels = (levels: Partial<Record<Kind, Level>>): Promise<unknown> => Promise.all(WINDOWS.map((w) => pages[w].evaluate((set) => Object.assign(document.documentElement.dataset, set),
      Object.fromEntries(Object.entries(levels).map(([kind, level]) => [ATTRIBUTE[kind as Kind], level])))))
    const expectLooks = (theme: string, kinds: Kind[], levels: Record<Kind, Level>): Promise<unknown> => Promise.all(WINDOWS.map((w) =>
      expect.poll(() => looks(pages[w], kinds), { timeout: 15_000, message: `${theme}, ${w}: ${kinds.map((k) => `${k} ${levels[k]}`).join(', ')}` })
        .toEqual(Object.fromEntries(kinds.map((k) => [k, look(k, levels[k])])))))
    const HIGH: Record<Kind, Level> = { gradients: 'high', snow: 'high', stars: 'high' }
    for (const theme of THEMES) {
      for (const w of WINDOWS) await pages[w].evaluate((t) => { document.documentElement.dataset.theme = t }, theme)
      const kinds: Kind[] = theme.startsWith('christmas') ? ['gradients', 'snow', 'stars'] : ['gradients', 'stars']
      await expectLooks(theme, kinds, HIGH)
      step(`${theme}: running at high on Recent ${(await motion(pages.recent)).css.join(', ')}`)
      // Each kind on its own; the other two stay high.
      for (const kind of kinds) {
        for (const level of ['off', 'low', 'high'] as const) {
          await setLevels({ [kind]: level })
          await expectLooks(theme, kinds, { ...HIGH, [kind]: level })
        }
      }
      step(`${theme}: ${kinds.join(', ')} each off, low and high in all windows`)
    }
    await setLevels({ gradients: 'medium', snow: 'medium', stars: 'medium' })
    await expectLooks('christmas-night', ['gradients', 'snow', 'stars'], { gradients: 'medium', snow: 'medium', stars: 'medium' })
    await setLevels(HIGH)
    step('christmas-night: all three medium in all windows')

    const snowLayers = (): Promise<{ content: string[]; pointer: string[]; animation: string[] }> => pages.recent.evaluate(() => {
      const layers = [getComputedStyle(document.body, '::before'), getComputedStyle(document.body, '::after'), getComputedStyle(document.getElementById('root')!, '::after')]
      const animated = [document.querySelector('.dashboard-card')!, document.querySelector('.card-header')!].map((e) => getComputedStyle(e).animationName)
      return { content: layers.map((l) => l.content), pointer: layers.map((l) => l.pointerEvents), animation: animated }
    })
    for (const w of WINDOWS) await pages[w].evaluate(() => { document.documentElement.dataset.theme = 'christmas' })
    const moving = await snowLayers()
    step(`christmas: snow content ${moving.content.join(', ')}; pointer-events ${moving.pointer.join(', ')}`)
    expect(moving.pointer, 'the snow layers take clicks').toEqual(['none', 'none', 'none'])
    await pages.recent.emulateMedia({ reducedMotion: 'reduce' })
    const still = await snowLayers()
    step(`christmas, reduced motion: snow content ${still.content.join(', ')}; animations ${still.animation.join(', ')}`)
    expect(still.content, 'snow under reduced motion').toEqual(['none', 'none', 'none'])
    expect(still.animation, 'card and header animation under reduced motion').toEqual(['none', 'none'])
    // As off, at every level: no snow, no stars, still gradients, and no timer.
    const reduced = { gradients: look('gradients', 'off'), snow: look('snow', 'off'), stars: look('stars', 'off') }
    for (const level of ['high', 'low'] as const) {
      await setLevels({ gradients: level, snow: level, stars: level })
      await expect.poll(() => looks(pages.recent, ['gradients', 'snow', 'stars']), { timeout: 15_000, message: `reduced motion at ${level}` }).toEqual(reduced)
      step(`christmas, reduced motion at ${level}: no snow, no stars, nothing moves`)
    }

    if (!predates) expect(mismatched, 'Midnight windows that differ from the base (both PNGs kept)').toEqual([])
  } finally {
    if (app) await app.close()
    server.close()
  }
})
