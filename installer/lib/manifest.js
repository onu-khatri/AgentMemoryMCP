'use strict';

const fs = require('node:fs');
const path = require('node:path');

const MANIFEST_NAME = 'install-manifest.json';

function manifestPath(target) {
  return path.join(target, MANIFEST_NAME);
}

function readManifest(target, warn = () => {}) {
  const file = manifestPath(target);
  if (!fs.existsSync(file)) return null;
  try {
    const parsed = JSON.parse(fs.readFileSync(file, 'utf8'));
    if (!parsed || typeof parsed !== 'object' || !parsed.hosts || typeof parsed.hosts !== 'object') {
      throw new Error('unexpected manifest shape');
    }
    return parsed;
  } catch (error) {
    warn(`Ignoring unreadable ${MANIFEST_NAME}: ${error.message}`);
    return null;
  }
}

function mergeManifest(existing, entries, { version, target, installedAt = new Date().toISOString() }) {
  const manifest = existing && existing.hosts
    ? { ...existing, hosts: { ...existing.hosts } }
    : { installer: 'onu-mcp-hosts', hosts: {} };

  manifest.installer = 'onu-mcp-hosts';
  manifest.version = version;
  manifest.target = target;
  manifest.installedAt = installedAt;

  for (const entry of entries) {
    manifest.hosts[entry.id] = { ...entry, installedAt };
  }

  return manifest;
}

function writeManifest(target, manifest) {
  fs.mkdirSync(target, { recursive: true });
  const file = manifestPath(target);
  fs.writeFileSync(file, `${JSON.stringify(manifest, null, 2)}\n`, 'utf8');
  return file;
}

module.exports = { MANIFEST_NAME, manifestPath, readManifest, mergeManifest, writeManifest };
