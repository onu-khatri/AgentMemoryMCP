'use strict';

class UsageError extends Error {
  constructor(message) {
    super(message);
    this.name = 'UsageError';
  }
}

const BOOLEAN_FLAGS = new Map([
  ['--all', 'all'],
  ['--force', 'force'],
  ['--skip-existing', 'skipExisting'],
  ['--dry-run', 'dryRun'],
  ['--list', 'list'],
  ['--help', 'help'],
  ['-h', 'help'],
  ['--version', 'version'],
  ['-v', 'version'],
  ['--skip-runtime-check', 'skipRuntimeCheck'],
  ['--no-color', 'noColor']
]);

const VALUE_FLAGS = new Map([
  ['--hosts', 'hosts'],
  ['--host', 'host'],
  ['--target', 'target']
]);

function splitFlag(token) {
  const index = token.indexOf('=');
  if (index === -1) return [token, undefined];
  return [token.slice(0, index), token.slice(index + 1)];
}

function splitHostList(value) {
  return String(value)
    .split(/[,;]/)
    .map((item) => item.trim())
    .filter(Boolean);
}

function parseArgs(argv = []) {
  const options = {
    all: false,
    hostIds: [],
    target: null,
    force: false,
    skipExisting: false,
    dryRun: false,
    list: false,
    help: false,
    version: false,
    skipRuntimeCheck: false,
    color: true
  };

  for (let index = 0; index < argv.length; index += 1) {
    const token = argv[index];
    if (typeof token !== 'string' || !token.startsWith('-')) {
      throw new UsageError(`Unexpected argument: ${token}`);
    }

    const [flag, inlineValue] = splitFlag(token);
    if (BOOLEAN_FLAGS.has(flag)) {
      if (inlineValue !== undefined) {
        throw new UsageError(`${flag} does not take a value.`);
      }
      const key = BOOLEAN_FLAGS.get(flag);
      if (key === 'noColor') {
        options.color = false;
      } else {
        options[key] = true;
      }
      continue;
    }

    if (!VALUE_FLAGS.has(flag)) {
      throw new UsageError(`Unknown option: ${flag}`);
    }

    const key = VALUE_FLAGS.get(flag);
    let value = inlineValue;
    if (value === undefined) {
      index += 1;
      value = argv[index];
      if (value === undefined || value.startsWith('--')) {
        throw new UsageError(`${flag} requires a value.`);
      }
    }
    if (value.length === 0) {
      throw new UsageError(`${flag} requires a non-empty value.`);
    }

    if (key === 'hosts') {
      options.hostIds.push(...splitHostList(value));
    } else if (key === 'host') {
      options.hostIds.push(value.trim());
    } else {
      options.target = value;
    }
  }

  if (options.force && options.skipExisting) {
    throw new UsageError('Use either --force or --skip-existing, not both.');
  }

  return options;
}

module.exports = { UsageError, parseArgs, splitHostList };
