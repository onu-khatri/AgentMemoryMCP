'use strict';

const REGISTRY = require('../hosts.json');
const { UsageError } = require('./args');

const ALIASES = new Map(Object.entries({
  session: 'session',
  sessions: 'session',
  sessionhost: 'session',
  memory: 'memory',
  memories: 'memory',
  memoryhost: 'memory',
  'aspnet-intelligence': 'aspnet-intelligence',
  'aspnet-intel': 'aspnet-intelligence',
  aspnet: 'aspnet-intelligence',
  apidb: 'aspnet-intelligence',
  'api-db': 'aspnet-intelligence',
  aspnetintelligence: 'aspnet-intelligence',
  aspnetintelligencehost: 'aspnet-intelligence',
  'source-code-analysis': 'source-code-analysis',
  'source-code': 'source-code-analysis',
  source: 'source-code-analysis',
  sca: 'source-code-analysis',
  sourcecodeanalysis: 'source-code-analysis',
  sourcecodeanalysishost: 'source-code-analysis',
  'database-query': 'database-query',
  database: 'database-query',
  db: 'database-query',
  dbq: 'database-query',
  databasequery: 'database-query',
  databasequeryhost: 'database-query'
}));

function normalizeHostId(value) {
  return String(value ?? '')
    .trim()
    .toLowerCase()
    .replace(/\.csproj$/, '')
    .replace(/^agentsession\.mcp\./, '')
    .replace(/-?host$/, '');
}

function assertRegistry(hosts) {
  const ids = new Set();
  const folders = new Set();
  for (const host of hosts) {
    for (const key of ['id', 'displayName', 'folder', 'project', 'executable', 'entryAssembly', 'docs']) {
      if (!host[key] || typeof host[key] !== 'string') {
        throw new Error(`Host registry entry is missing "${key}".`);
      }
    }
    for (const key of ['id', 'folder']) {
      if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(host[key])) {
        throw new Error(`Host ${key} is not path-safe: ${host[key]}`);
      }
    }
    if (host.executable.includes('/') || host.executable.includes('\\')) {
      throw new Error(`Host executable must be a file name: ${host.executable}`);
    }
    if (ids.has(host.id)) {
      throw new Error(`Duplicate host id: ${host.id}`);
    }
    if (folders.has(host.folder)) {
      throw new Error(`Duplicate host folder: ${host.folder}`);
    }
    ids.add(host.id);
    folders.add(host.folder);
  }
}

function loadHosts() {
  const hosts = REGISTRY.map((host) => ({
    ...host,
    prerequisites: [...(host.prerequisites ?? [])]
  }));
  assertRegistry(hosts);
  return hosts;
}

function findHost(value) {
  const normalized = normalizeHostId(value);
  const id = ALIASES.get(normalized) ?? normalized;
  return loadHosts().find((host) => host.id === id) ?? null;
}

function resolveSelection(values) {
  const hosts = loadHosts();
  const wanted = new Set();
  for (const value of values ?? []) {
    const host = findHost(value);
    if (!host) {
      throw new UsageError(`Unknown host "${value}". Valid hosts: ${hosts.map((item) => item.id).join(', ')}.`);
    }
    wanted.add(host.id);
  }
  return hosts.filter((host) => wanted.has(host.id));
}

function formatHostList(hosts = loadHosts()) {
  return hosts.map((host) => `  ${host.id.padEnd(24)} ${host.displayName}`).join('\n');
}

module.exports = { loadHosts, findHost, resolveSelection, formatHostList, normalizeHostId, ALIASES };
