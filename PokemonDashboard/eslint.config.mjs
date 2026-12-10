import js from '@eslint/js'
import { defineConfig } from 'eslint/config'
import tseslint from 'typescript-eslint'

const R8 = 'Call the backend through services/apiClient.ts so URLs and error handling live in one place.'

export default defineConfig(
  js.configs.recommended,
  tseslint.configs.recommendedTypeChecked,
  { languageOptions: { parserOptions: { projectService: true, tsconfigRootDir: import.meta.dirname } } },
  {
    rules: {
      '@typescript-eslint/no-misused-promises': 'warn',
      '@typescript-eslint/no-floating-promises': 'warn',
      '@typescript-eslint/no-unnecessary-type-assertion': 'warn',
      '@typescript-eslint/no-base-to-string': 'warn',
      '@typescript-eslint/no-unsafe-return': 'warn',
      '@typescript-eslint/no-unsafe-argument': 'warn',
      '@typescript-eslint/require-await': 'warn'
    }
  },
  {
    files: ['src/**/*.{ts,tsx}'],
    ignores: ['src/main/**', 'src/renderer/src/services/apiClient.ts'],
    rules: {
      'no-restricted-syntax': [
        'warn',
        { selector: "CallExpression[callee.name='fetch']", message: R8 },
        { selector: "MemberExpression[property.name='fetch'][object.name=/^(window|globalThis|self)$/]", message: R8 },
        { selector: "NewExpression[callee.name=/^(XMLHttpRequest|WebSocket|EventSource)$/]", message: R8 },
        { selector: "MemberExpression[property.name='request'][object.property.name='api']", message: R8 },
        { selector: "ImportDeclaration[source.value=/^(@microsoft\\/signalr|ws|eventsource)$/]", message: R8 }
      ]
    }
  }
)
