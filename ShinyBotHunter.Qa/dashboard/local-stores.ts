import { spawnSync } from 'child_process'
import * as fs from 'fs'
import * as path from 'path'

const backendDir = path.join(path.resolve(__dirname, '..', '..'), 'ShinyBotHunter')
const LOCAL = ['localhost', '127.0.0.1']

/** qa-automation NFR-4: the backend's Mongo and Postgres hosts; throws unless every one is on this PC (192.168.1.4 is production). */
export function localStoreHosts(): { Mongo: string; Postgres: string } {
  // The backend builds its configuration from appsettings.json then user secrets, with no environment variables, so this reads the same two.
  const list = spawnSync('dotnet', ['user-secrets', 'list', '--project', backendDir], { encoding: 'utf8' })
  if (list.status !== 0) throw new Error(`dotnet user-secrets list exited with ${list.status}; the backend's store hosts are unknown`)
  const appsettings = JSON.parse(fs.readFileSync(path.join(backendDir, 'appsettings.json'), 'utf8'))
  const value = (section: string, key: string): string => {
    const prefix = `${section}:${key} = `.toLowerCase()
    const secret = list.stdout.split(/\r?\n/).find((l) => l.toLowerCase().startsWith(prefix))
    return secret ? secret.slice(prefix.length).trim() : appsettings[section][key]
  }
  const withoutPort = (host: string): string => host.trim().replace(/:\d+$/, '')
  const mongoUrl = value('ApplicationSettings', 'MongoDbUrl').split(/[/?]/)[0]
  const pgHost = value('ConnectionStrings', 'DefaultConnection').split(';').map((p) => p.split('='))
    .find(([k]) => ['host', 'server'].includes(k.trim().toLowerCase()))?.[1] ?? ''
  const hosts = {
    Mongo: mongoUrl.slice(mongoUrl.lastIndexOf('@') + 1).split(',').map(withoutPort),
    Postgres: pgHost.split(',').map(withoutPort)
  }
  for (const [store, storeHosts] of Object.entries(hosts)) {
    for (const host of storeHosts) {
      if (!LOCAL.includes(host.toLowerCase())) throw new Error(`the backend's ${store} is on "${host}", not localhost or 127.0.0.1; refusing to run`)
    }
  }
  return { Mongo: hosts.Mongo.join(','), Postgres: hosts.Postgres.join(',') }
}
