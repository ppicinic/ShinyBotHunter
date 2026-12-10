import js from '@eslint/js'
import { defineConfig } from 'eslint/config'
import tseslint from 'typescript-eslint'

const R15 =
  'Import this from driver.ts. A fixed wait passes on a fast day and fails on a slow one; poll the state with expect.poll.'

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
    rules: {
      'no-restricted-syntax': [
        'warn',
        { selector: 'FunctionDeclaration[id.name=/^(sleep|readParty|readTile|sha256)$/]', message: R15 },
        { selector: 'VariableDeclarator[id.name=/^(sleep|readParty|readTile|sha256)$/]', message: R15 },
        { selector: "CallExpression[callee.property.name='waitForTimeout']", message: R15 },
        { selector: "CallExpression[callee.name='fetch']", message: R15 }
      ]
    }
  }
)
