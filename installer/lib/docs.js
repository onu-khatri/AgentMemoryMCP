'use strict';

const fs = require('node:fs');
const path = require('node:path');

function renderDoc(content, vars) {
  return content.replace(/\{\{([A-Z_]+)\}\}/g, (match, key) => (
    Object.prototype.hasOwnProperty.call(vars, key) ? String(vars[key]) : match
  ));
}

function jsonPath(value) {
  return JSON.stringify(value).slice(1, -1);
}

function hostVars(target, host, version) {
  const executablePath = path.join(target, host.folder, host.executable);
  return {
    TARGET: target,
    TARGET_JSON: jsonPath(target),
    VERSION: version,
    HOST: host.id,
    HOST_FOLDER: host.folder,
    DISPLAY_NAME: host.displayName,
    EXE: host.executable,
    EXE_PATH: executablePath,
    EXE_PATH_JSON: jsonPath(executablePath)
  };
}

function copyFileRendered(source, destination, vars) {
  fs.mkdirSync(path.dirname(destination), { recursive: true });
  const content = renderDoc(fs.readFileSync(source, 'utf8'), vars);
  fs.writeFileSync(destination, content, 'utf8');
}

function copyDocs({ packageRoot, target, hosts, version }) {
  const written = [];
  const shared = [
    ['README.md', 'README.md'],
    ['MCP-CLIENT-CONFIG.md', 'MCP-CLIENT-CONFIG.md']
  ];

  for (const [sourceName, destinationName] of shared) {
    const source = path.join(packageRoot, 'docs', sourceName);
    if (!fs.existsSync(source)) continue;
    const destination = path.join(target, destinationName);
    copyFileRendered(source, destination, {
      TARGET: target,
      TARGET_JSON: jsonPath(target),
      VERSION: version
    });
    written.push(destination);
  }

  for (const host of hosts) {
    const source = path.join(packageRoot, host.docs);
    if (!fs.existsSync(source)) continue;
    const destination = path.join(target, host.folder, 'README.md');
    copyFileRendered(source, destination, hostVars(target, host, version));
    written.push(destination);
  }

  return written;
}

module.exports = { renderDoc, jsonPath, hostVars, copyDocs };
