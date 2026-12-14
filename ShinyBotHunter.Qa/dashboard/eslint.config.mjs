import js from '@eslint/js'
import { defineConfig } from 'eslint/config'
import tseslint from 'typescript-eslint'

const R15 =
  'Import this from driver.ts. A fixed wait passes on a fast day and fails on a slow one; poll the state with expect.poll, or name a kept wait with settle(ms, reason).'

const SHARED = ['sleep', 'settle', 'sha256', 'readParty', 'readTile', 'backendLog', 'backendLines', 'backendEntries', 'waitForLine', 'rest',
  'dashboardState', 'settings', 'psql', 'mongo', 'discordGet', 'apiHawk', 'shownSubscriptions']

const r15 = (names) => ['error',
  { selector: `FunctionDeclaration[id.name=/^(${names.join('|')})$/]`, message: R15 },
  { selector: `VariableDeclarator[id.name=/^(${names.join('|')})$/]`, message: R15 },
  { selector: "CallExpression[callee.property.name='waitForTimeout']", message: R15 },
  { selector: "CallExpression[callee.name='sleep']:not(WhileStatement *, DoWhileStatement *)", message: R15 },
  { selector: "CallExpression[callee.name='fetch']", message: R15 }
]

// R15 kept sites, by file and name. driver.ts holds no game address, so each game's memory reader stays in its game module.
const KEPT = {
  'static.ts': ['readTile', 'waitForLine'], // HGSS tile from memory; waitForLine wraps driver's with the HGSS fail rule
  'rs-wild.ts': ['readTile', 'waitForLine'], // RS tile from memory; waitForLine wraps driver's with the RS fail rule
  'dppt-starter.ts': ['readTile', 'readParty'], // DPPt tile and party from memory, by flavor
  'rs-training.ts': ['readParty'], // RS party from memory
  'local-stores.ts': ['mongo'] // a list of Mongo hosts, not the mongosh call
}

export default defineConfig(
  js.configs.recommended,
  tseslint.configs.recommended,
  {
    rules: {
      '@typescript-eslint/no-explicit-any': 'warn',
      'preserve-caught-error': 'warn',
      'no-useless-assignment': 'warn'
    }
  },
  {
    files: ['**/*.ts'],
    ignores: ['driver.ts'],
    rules: { 'no-restricted-syntax': r15(SHARED) }
  },
  ...Object.entries(KEPT).map(([file, names]) => ({
    files: [file],
    rules: { 'no-restricted-syntax': r15(SHARED.filter((n) => !names.includes(n))) }
  }))
)
