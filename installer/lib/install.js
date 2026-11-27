'use strict';

const fs = require('node:fs');
const path = require('node:path');
const { readManifest, mergeManifest, writeManifest, manifestPath } = require('./manifest');
const { copyDocs } = require('./docs');

function hostSource(packageRoot, host) {
  return path.join(packageRoot, 'hosts', host.id);
}

function hostDestination(target, host) {
  return path.join(target, host.folder);
}

function assertHostSource(source, host) {
  if (!fs.existsSync(source) || !fs.statSync(source).isDirectory()) {
    throw new Error(`Missing published files for "${host.id}" at ${source}. Run installer/scripts/build-package.ps1 first.`);
  }

  const base = host.entryAssembly.replace(/\.dll$/i, '');
  const required = [
    host.executable,
    host.entryAssembly,
    `${base}.runtimeconfig.json`,
    `${base}.deps.json`
  ];
  const missing = required.filter((name) => !fs.existsSync(path.join(source, name)));
  if (missing.length > 0) {
    throw new Error(`Published files for "${host.id}" are incomplete: ${missing.join(', ')}. Rebuild the package.`);
  }
}

function removeDestination(destination) {
  try {
    fs.rmSync(destination, { recursive: true, force: true });
  } catch (error) {
    if (error && ['EBUSY', 'EPERM', 'EACCES'].includes(error.code)) {
      throw new Error(
        `Cannot replace ${destination} because a host is running. Close all MCP client/OpenCode instances and re-run with --force.`
      );
    }
    throw error;
  }
}

async function installHosts({
  packageRoot,
  hosts,
  target,
  force = false,
  skipExisting = false,
  dryRun = false,
  version,
  confirmOverwrite = null,
  log = () => {}
}) {
  const installed = [];
  const skipped = [];
  const entries = [];

  for (const host of hosts) {
    const source = hostSource(packageRoot, host);
    if (!dryRun) {
      assertHostSource(source, host);
    }

    const destination = hostDestination(target, host);
    const exists = fs.existsSync(destination);

    if (exists && skipExisting) {
      skipped.push({ host, destination, reason: 'already installed' });
      log(`skip ${host.id} (already installed)`);
      continue;
    }

    if (exists && !force) {
      const approved = confirmOverwrite ? await confirmOverwrite(host, destination) : false;
      if (!approved) {
        skipped.push({ host, destination, reason: 'existing folder kept' });
        log(`skip ${host.id} (existing folder kept)`);
        continue;
      }
    }

    if (!dryRun) {
      if (exists) removeDestination(destination);
      fs.mkdirSync(path.dirname(destination), { recursive: true });
      fs.cpSync(source, destination, { recursive: true });
    }

    installed.push({ host, destination });
    entries.push({ id: host.id, folder: host.folder, executable: path.join(host.folder, host.executable) });
    log(`${dryRun ? 'would install' : 'install'} ${host.id} -> ${destination}`);
  }

  if (!dryRun && installed.length > 0) {
    const existing = readManifest(target, (message) => log(`warning: ${message}`));
    const manifest = mergeManifest(existing, entries, { version, target });
    const file = writeManifest(target, manifest);
    copyDocs({ packageRoot, target, hosts: installed.map((item) => item.host), version });
    log(`manifest ${file}`);
  }

  return { installed, skipped, manifestPath: manifestPath(target) };
}

module.exports = { installHosts, assertHostSource, hostSource, hostDestination, removeDestination };
