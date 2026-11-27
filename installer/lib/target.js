'use strict';

const os = require('node:os');
const path = require('node:path');
const { UsageError } = require('./args');

function expandEnvironmentVariables(value, env) {
  return value.replace(/%([^%]+)%/g, (match, name) => {
    if (name.toLowerCase() === 'userprofile') {
      return env.USERPROFILE || os.homedir();
    }
    if (env[name] !== undefined) return env[name];
    if (env[name.toUpperCase()] !== undefined) return env[name.toUpperCase()];
    throw new UsageError(`Environment variable %${name}% is not set.`);
  });
}

function resolveTarget(value, { home = os.homedir(), env = process.env } = {}) {
  const raw = value && value.trim() ? value.trim() : path.join(home, '.onu');
  let expanded = expandEnvironmentVariables(raw, { ...env, USERPROFILE: env.USERPROFILE || home });
  if (expanded === '~') {
    expanded = home;
  } else if (expanded.startsWith('~/') || expanded.startsWith('~\\')) {
    expanded = path.join(home, expanded.slice(2));
  }
  return path.resolve(expanded);
}

module.exports = { expandEnvironmentVariables, resolveTarget };
