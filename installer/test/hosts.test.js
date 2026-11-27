'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { loadHosts, findHost, resolveSelection, normalizeHostId } = require('../lib/hosts');

const repoRoot = path.resolve(__dirname, '..', '..');

test('registry has the five current hosts', () => {
  const hosts = loadHosts();
  assert.deepEqual(hosts.map((host) => host.id), [
    'session',
    'memory',
    'aspnet-intelligence',
    'source-code-analysis',
    'database-query'
  ]);
});

test('every registry project and docs file exists', () => {
  for (const host of loadHosts()) {
    assert.ok(fs.existsSync(path.join(repoRoot, host.project)), `missing project ${host.project}`);
    assert.ok(fs.existsSync(path.join(__dirname, '..', host.docs)), `missing docs ${host.docs}`);
    assert.equal(host.executable, `${path.basename(host.project, '.csproj')}.exe`);
    assert.equal(host.entryAssembly, `${path.basename(host.project, '.csproj')}.dll`);
    assert.match(host.folder, /^[a-z0-9]+(?:-[a-z0-9]+)*$/);
  }
});

test('normalizes full project names', () => {
  assert.equal(normalizeHostId('AgentSession.MCP.SessionHost'), 'session');
  assert.equal(normalizeHostId('AgentSession.MCP.DatabaseQueryHost'), 'databasequery');
  assert.equal(normalizeHostId('aspnet-intelligence-host'), 'aspnet-intelligence');
});

test('resolves aliases and full project names', () => {
  assert.equal(findHost('AgentSession.MCP.SessionHost').id, 'session');
  assert.equal(findHost('sca').id, 'source-code-analysis');
  assert.equal(findHost('api-db').id, 'aspnet-intelligence');
  assert.equal(findHost('db').id, 'database-query');
});

test('resolves a selection in registry order without duplicates', () => {
  const selected = resolveSelection(['db', 'session', 'AgentSession.MCP.SessionHost']);
  assert.deepEqual(selected.map((host) => host.id), ['session', 'database-query']);
});

test('rejects unknown host ids with the valid list', () => {
  assert.throws(() => resolveSelection(['nope']), /Unknown host "nope".*session/);
});
