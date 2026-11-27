'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { installHosts, assertHostSource } = require('../lib/install');

const host = {
  id: 'session',
  displayName: 'Session',
  folder: 'session',
  executable: 'Session.exe',
  entryAssembly: 'Session.dll',
  docs: 'docs/hosts/session.md'
};

function write(file, content = '') {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, content, 'utf8');
}

function createPackageRoot() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'onu-installer-pkg-'));
  const source = path.join(root, 'hosts', host.id);
  for (const name of ['Session.exe', 'Session.dll', 'Session.runtimeconfig.json', 'Session.deps.json']) {
    write(path.join(source, name), name);
  }
  write(path.join(root, 'docs', 'README.md'), '# Help\n\nTarget: {{TARGET}}\nVersion: {{VERSION}}\n');
  write(path.join(root, 'docs', 'MCP-CLIENT-CONFIG.md'), 'Config for {{TARGET}}\n');
  write(path.join(root, 'docs', 'hosts', 'session.md'), '# Session\n\nExe: {{EXE_PATH}}\n');
  return root;
}

function tempTarget() {
  return fs.mkdtempSync(path.join(os.tmpdir(), 'onu-installer-target-'));
}

test('installs a host, docs, and a manifest', async () => {
  const packageRoot = createPackageRoot();
  const target = tempTarget();
  try {
    const result = await installHosts({
      packageRoot,
      hosts: [host],
      target,
      version: '1.2.3'
    });

    assert.equal(result.installed.length, 1);
    assert.ok(fs.existsSync(path.join(target, 'session', 'Session.exe')));
    assert.ok(fs.existsSync(path.join(target, 'session', 'README.md')));
    assert.ok(fs.existsSync(path.join(target, 'README.md')));
    assert.ok(fs.existsSync(path.join(target, 'MCP-CLIENT-CONFIG.md')));

    const help = fs.readFileSync(path.join(target, 'README.md'), 'utf8');
    assert.match(help, new RegExp(target.replace(/\\/g, '\\\\')));
    assert.match(help, /Version: 1\.2\.3/);

    const manifest = JSON.parse(fs.readFileSync(path.join(target, 'install-manifest.json'), 'utf8'));
    assert.equal(manifest.version, '1.2.3');
    assert.equal(manifest.hosts.session.executable, path.join('session', 'Session.exe'));
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(target, { recursive: true, force: true });
  }
});

test('merges an existing manifest instead of dropping prior hosts', async () => {
  const packageRoot = createPackageRoot();
  const target = tempTarget();
  try {
    write(
      path.join(target, 'install-manifest.json'),
      JSON.stringify({ installer: 'onu-mcp-hosts', hosts: { memory: { folder: 'memory' } } })
    );

    await installHosts({ packageRoot, hosts: [host], target, version: '1.2.3' });

    const manifest = JSON.parse(fs.readFileSync(path.join(target, 'install-manifest.json'), 'utf8'));
    assert.ok(manifest.hosts.memory);
    assert.ok(manifest.hosts.session);
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(target, { recursive: true, force: true });
  }
});

test('skipExisting preserves the existing folder', async () => {
  const packageRoot = createPackageRoot();
  const target = tempTarget();
  try {
    write(path.join(target, 'session', 'keep.txt'), 'keep');
    const result = await installHosts({
      packageRoot,
      hosts: [host],
      target,
      skipExisting: true,
      version: '1.2.3'
    });

    assert.equal(result.installed.length, 0);
    assert.equal(result.skipped.length, 1);
    assert.ok(fs.existsSync(path.join(target, 'session', 'keep.txt')));
    assert.ok(!fs.existsSync(path.join(target, 'session', 'Session.exe')));
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(target, { recursive: true, force: true });
  }
});

test('force replaces the existing folder', async () => {
  const packageRoot = createPackageRoot();
  const target = tempTarget();
  try {
    write(path.join(target, 'session', 'old.txt'), 'old');
    const result = await installHosts({
      packageRoot,
      hosts: [host],
      target,
      force: true,
      version: '1.2.3'
    });

    assert.equal(result.installed.length, 1);
    assert.ok(!fs.existsSync(path.join(target, 'session', 'old.txt')));
    assert.ok(fs.existsSync(path.join(target, 'session', 'Session.exe')));
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(target, { recursive: true, force: true });
  }
});

test('declining overwrite skips the existing folder', async () => {
  const packageRoot = createPackageRoot();
  const target = tempTarget();
  try {
    write(path.join(target, 'session', 'keep.txt'), 'keep');
    const result = await installHosts({
      packageRoot,
      hosts: [host],
      target,
      version: '1.2.3',
      confirmOverwrite: async () => false
    });

    assert.equal(result.installed.length, 0);
    assert.equal(result.skipped.length, 1);
    assert.ok(fs.existsSync(path.join(target, 'session', 'keep.txt')));
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(target, { recursive: true, force: true });
  }
});

test('dryRun writes nothing', async () => {
  const packageRoot = createPackageRoot();
  const target = path.join(tempTarget(), 'nested');
  try {
    const result = await installHosts({
      packageRoot,
      hosts: [host],
      target,
      dryRun: true,
      version: '1.2.3'
    });

    assert.equal(result.installed.length, 1);
    assert.ok(!fs.existsSync(target));
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(path.dirname(target), { recursive: true, force: true });
  }
});

test('incomplete published source fails with a build hint', async () => {
  const packageRoot = createPackageRoot();
  const source = path.join(packageRoot, 'hosts', host.id);
  fs.rmSync(path.join(source, 'Session.exe'));
  try {
    assert.throws(() => assertHostSource(source, host), /incomplete.*Session\.exe.*Rebuild/);
  } finally {
    fs.rmSync(packageRoot, { recursive: true, force: true });
  }
});

test('locked host folder produces an upgrade hint', async () => {
  const packageRoot = createPackageRoot();
  const target = tempTarget();
  const destination = path.join(target, 'session');
  fs.mkdirSync(destination, { recursive: true });
  const originalRemove = fs.rmSync;
  fs.rmSync = (candidate, options) => {
    if (path.resolve(candidate) === path.resolve(destination)) {
      const error = new Error('resource busy or locked');
      error.code = 'EBUSY';
      throw error;
    }
    return originalRemove(candidate, options);
  };
  try {
    await assert.rejects(
      installHosts({ packageRoot, hosts: [host], target, force: true, version: '1.2.3' }),
      /Close all MCP client\/OpenCode instances/
    );
  } finally {
    fs.rmSync = originalRemove;
    fs.rmSync(packageRoot, { recursive: true, force: true });
    fs.rmSync(target, { recursive: true, force: true });
  }
});
