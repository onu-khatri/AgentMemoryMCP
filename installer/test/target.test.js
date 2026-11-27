'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const os = require('node:os');
const path = require('node:path');
const { UsageError } = require('../lib/args');
const { resolveTarget } = require('../lib/target');

test('defaults to the user home .onu folder', () => {
  const home = path.join(os.tmpdir(), 'onu-home');
  assert.equal(resolveTarget(null, { home, env: {} }), path.resolve(path.join(home, '.onu')));
});

test('expands a leading tilde', () => {
  const home = path.join(os.tmpdir(), 'onu-home');
  assert.equal(resolveTarget('~/.onu', { home, env: {} }), path.resolve(path.join(home, '.onu')));
});

test('expands %USERPROFILE%', () => {
  const home = path.join(os.tmpdir(), 'onu-home');
  assert.equal(
    resolveTarget('%USERPROFILE%\\.onu', { home, env: { USERPROFILE: home } }),
    path.resolve(path.join(home, '.onu'))
  );
});

test('falls back to the home directory for %USERPROFILE%', () => {
  const home = path.join(os.tmpdir(), 'onu-home');
  assert.equal(resolveTarget('%USERPROFILE%\\.onu', { home, env: {} }), path.resolve(path.join(home, '.onu')));
});

test('expands other environment variables', () => {
  const home = path.join(os.tmpdir(), 'onu-home');
  assert.equal(
    resolveTarget('%ONU_INSTALL_ROOT%\\hosts', { home, env: { ONU_INSTALL_ROOT: home } }),
    path.resolve(path.join(home, 'hosts'))
  );
});

test('rejects an unset environment variable', () => {
  assert.throws(
    () => resolveTarget('%ONU_MISSING%\\hosts', { home: os.tmpdir(), env: {} }),
    UsageError
  );
});
