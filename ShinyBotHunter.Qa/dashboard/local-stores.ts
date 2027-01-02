import { spawnSync } from 'child_process'
import * as fs from 'fs'
import * as path from 'path'

const backendDir = path.join(path.resolve(__dirname, '..', '..'), 'ShinyBotHunter')
const LOCAL = ['localhost', '127.0.0.1']

function connectionPairs(conn: string): [string, string][] {
  const pairs: [string, string][] = []
  let at = 0
  while (at < conn.length) {
    const eq = conn.indexOf('=', at)
    if (eq === -1) break
    const key = conn.slice(at, eq).split(';').at(-1)!.trim().toLowerCase()
    let i = eq + 1
    while (conn[i] === ' ') i++
    let value = ''
    const quote = conn[i]
    if (quote === "'" || quote === '"') {
      for (i++; i < conn.length; i++) {
        if (conn[i] !== quote) value += conn[i]
        else if (conn[i + 1] === quote) value += conn[i++]
        else break
      }
      i = conn.indexOf(';', i)
    } else {
      const end = conn.indexOf(';', i)
      value = conn.slice(i, end === -1 ? undefined : end).trim()
      i = end
    }
    pairs.push([key, value])
    at = i === -1 ? conn.length : i + 1
  }
  return pairs
}

/** qa-automation NFR-4: the backend's store settings from one read; throws unless every Mongo and Postgres host is on this PC (192.168.1.4 is production). */
export function localStores(): {
  hosts: { Mongo: string; Postgres: string }
  mongoUri: string
  pg: { host: string; port?: string; database?: string; user?: string; password?: string }
  value: (section: string, key: string) => string
} {
  // The backend builds its configuration from appsettings.json then user secrets, with no environment variables, so this reads the same two.
  const list = spawnSync('dotnet', ['user-secrets', 'list', '--project', backendDir], { encoding: 'utf8' })
  if (list.status !== 0) throw new Error(`dotnet user-secrets list exited with ${list.status}; the backend's store hosts are unknown`)
  const appsettings = JSON.parse(fs.readFileSync(path.join(backendDir, 'appsettings.json'), 'utf8').replace(/:\s*(\d{16,})/g, ': "$1"'))
  const value = (section: string, key: string): string => {
    const name = `${section}:${key}`.toLowerCase()
    const secret = list.stdout.split(/\r?\n/).find((l) => l.includes('=') && l.slice(0, l.indexOf('=')).trim().toLowerCase() === name)
    const found = secret !== undefined ? secret.slice(secret.indexOf('=') + 1).trim() : key.split(':').reduce((at, part) => at?.[part], appsettings[section])
    if (found === undefined || found === null || String(found).trim() === '') throw new Error(`no ${section}:${key} in the backend user secrets or appsettings.json`)
    return String(found).trim()
  }
  const local = (key: string, hosts: string[]): string => {
    for (const host of hosts) {
      if (!LOCAL.includes(host.toLowerCase())) throw new Error(`${key} names host "${host}", not localhost or 127.0.0.1; refusing to run`)
    }
    return hosts.join(',')
  }
  const withoutPort = (host: string): string => host.trim().replace(/:\d+$/, '')

  const mongoUrl = value('ApplicationSettings', 'MongoDbUrl')
  if (!/^([^:@/?#]+(:[^@/?#]*)?@)?[^@/?#,]+(,[^@/?#,]+)*$/.test(mongoUrl)) {
    throw new Error("ApplicationSettings:MongoDbUrl must be [user[:password]@]host[:port][,host[:port]...] with no '@', '/', '?' or '#' inside a part; refusing to run")
  }
  const mongo = local('ApplicationSettings:MongoDbUrl', mongoUrl.slice(mongoUrl.indexOf('@') + 1).split(',').map(withoutPort))
  const database = value('ApplicationSettings', 'MongoDbDatabase')
  if (!/^[A-Za-z0-9_-]+$/.test(database)) throw new Error('ApplicationSettings:MongoDbDatabase must be letters, digits, _ or - only; refusing to run')

  const pairs = connectionPairs(value('ConnectionStrings', 'DefaultConnection'))
  const pgHosts = pairs.filter(([k]) => k === 'host' || k === 'server').flatMap(([, v]) => v.split(',')).map(withoutPort)
  if (pgHosts.length === 0) throw new Error('no Host in ConnectionStrings:DefaultConnection')
  const postgres = local('ConnectionStrings:DefaultConnection Host', pgHosts)
  const last = (...keys: string[]): string | undefined => pairs.filter(([k]) => keys.includes(k)).at(-1)?.[1]
  return {
    hosts: { Mongo: mongo, Postgres: postgres },
    mongoUri: `mongodb://${mongoUrl}/${database}?directConnection=true`,
    pg: {
      host: last('host', 'server')!, port: last('port'), database: last('database'), user: last('username', 'user id'), password: last('password')
    },
    value
  }
}

export const localStoreHosts = (): { Mongo: string; Postgres: string } => localStores().hosts
