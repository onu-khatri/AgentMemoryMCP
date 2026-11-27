'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { parseArgs, UsageError } = require('../lib/args');

test('parses --all and --target', () => {
  const options = parseArgs(['--all', '--target', 'C:\\work\\.onu']);
  assert.equal(options.all, true);
  assert.equal(options.target, 'C:\\work\\.onu');
});

test('parses comma and semicolon host lists', () => {
  const options = parseArgs(['--hosts', 'session, memory; db']);
  assert.deepEqual(options.hostIds, ['session', 'memory', 'db']);
});

test('parses repeated --host values', () => {
  const options = parseArgs(['--host', 'session', '--host=memory']);
  assert.deepEqual(options.hostIds, ['session', 'memory']);
});

test('parses boolean installation flags', () => {
  const options = parseArgs(['--force', '--dry-run', '--skip-runtime-check', '--no-color']);
  assert.equal(options.force, true);
  assert.equal(options.dryRun, true);
  assert.equal(options.skipRuntimeCheck, true);
  assert.equal(options.color, false);
});

test('parses --skip-existing', () => {
  const options = parseArgs(['--skip-existing']);
  assert.equal(options.skipExisting, true);
});

test('rejects --force with --skip-existing', () => {
  assert.throws(() => parseArgs(['--force', '--skip-existing']), UsageError);
});

test('rejects unknown options', () => {
  assert.throws(() => parseArgs(['--wat']), UsageError);
});

test('rejects a missing value', () => {
  assert.throws(() => parseArgs(['--hosts']), UsageError);
  assert.throws(() => parseArgs(['--target', '--all']), UsageError);
});

test('rejects bare positional arguments', () => {
  assert.throws(() => parseArgs(['session']), UsageError);
});

test('parses help and version', () => {
  assert.equal(parseArgs(['--help']).help, true);
  assert.equal(parseArgs(['-h']).help, true);
  assert.equal(parseArgs(['--version']).version, true);
  assert.equal(parseArgs(['-v']).version, true);
});
