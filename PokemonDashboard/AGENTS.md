# PokemonDashboard: instructions for agents

The operator UI: the Electron main process in `src/main/`, the React renderer in `src/renderer/`, and the types both use in `src/shared/`.

- The renderer calls the backend only through `src/renderer/src/services/apiClient.ts`, one function per endpoint. Each call goes over IPC to the main process, which makes the request. ESLint's R8 refuses any other fetch, socket or SignalR import outside `src/main/`.
- SignalR runs in the main process (`src/main/signalRClient.ts`) and reaches the windows over IPC. The IPC channel names are in `src/shared/windowContracts.ts`.
- `src/renderer/src/types/api.ts` and `src/shared/windowContracts.ts` mirror the backend's records by hand. `ApiContractTests` fails when one of their properties is not on the C# type, or when an interface is not in exactly one of its lists (`Named`, `Anonymous`, `NotWire`). It does not compare types, and does not notice a C# property the TypeScript lacks: check both when you change a record.
- The QA specs find controls by `data-testid`, and `ci-local` does not run them: search `ShinyBotHunter.Qa/dashboard/` before you rename or remove one.
