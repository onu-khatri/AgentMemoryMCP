'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { createState, move, toggle, toggleAll, renderLines } = require('../lib/prompt');

const hosts = [
  { id: 'session', displayName: 'Session', tools: 6 },
  { id: 'memory', displayName: 'Memory', tools: 20 }
];

test('starts unchecked on the first row', () => {
  const state = createState(hosts);
  assert.equal(state.index, 0);
  assert.equal(state.selected.size, 0);
  assert.equal(state.hosts, hosts);
});

test('move wraps in both directions', () => {
  const state = createState(hosts);
  move(state, -1, hosts.length);
  assert.equal(state.index, 1);
  move(state, 1, hosts.length);
  assert.equal(state.index, 0);
});

test('toggle selects and deselects the current row', () => {
  const state = createState(hosts);
  toggle(state, 0);
  assert.deepEqual([...state.selected], ['session']);
  toggle(state, 0);
  assert.equal(state.selected.size, 0);
});

test('toggleAll selects every host then clears', () => {
  const state = createState(hosts);
  toggleAll(state, hosts);
  assert.deepEqual([...state.selected], ['session', 'memory']);
  toggleAll(state, hosts);
  assert.equal(state.selected.size, 0);
});

test('renderLines marks selection and keeps a stable line count', () => {
  const state = createState(hosts);
  const initial = renderLines(hosts, state);
  toggle(state, 1);
  const selected = renderLines(hosts, state);
  assert.equal(initial.length, selected.length);
  assert.match(selected.join('\n'), /\[x\] Memory \(memory, 20 tools\)/);
  assert.match(selected.join('\n'), /> \[ \] Session \(session, 6 tools\)/);
});
