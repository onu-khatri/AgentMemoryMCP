'use strict';

const readline = require('node:readline');
const { UsageError } = require('./args');

function createState(hosts = []) {
  return { index: 0, selected: new Set(), message: '', hosts };
}

function move(state, delta, count) {
  if (count <= 0) return state;
  state.index = (state.index + delta + count) % count;
  return state;
}

function toggle(state, index, hosts = state.hosts ?? []) {
  const host = hosts[index];
  if (!host) return state;
  if (state.selected.has(host.id)) {
    state.selected.delete(host.id);
  } else {
    state.selected.add(host.id);
  }
  return state;
}

function toggleAll(state, hosts) {
  if (state.selected.size === hosts.length) {
    state.selected = new Set();
  } else {
    state.selected = new Set(hosts.map((host) => host.id));
  }
  return state;
}

function renderLines(hosts, state) {
  const lines = [];
  lines.push('Select hosts to install (Up/Down move, Space toggle, a=all, Enter confirm)');
  hosts.forEach((host, index) => {
    const cursor = index === state.index ? '>' : ' ';
    const mark = state.selected.has(host.id) ? 'x' : ' ';
    const tools = host.tools ? `, ${host.tools} tools` : '';
    lines.push(`${cursor} [${mark}] ${host.displayName} (${host.id}${tools})`);
  });
  lines.push(state.message || '');
  return lines;
}

async function selectHosts(hosts) {
  if (!process.stdin.isTTY || !process.stdout.isTTY) {
    throw new UsageError('No interactive terminal detected. Re-run with --all or --hosts <ids>.');
  }

  const state = createState(hosts);
  let rendered = 0;

  const draw = () => {
    const lines = renderLines(hosts, state);
    if (rendered > 0) readline.moveCursor(process.stdout, 0, -rendered);
    for (const line of lines) {
      readline.cursorTo(process.stdout, 0);
      readline.clearLine(process.stdout, 0);
      process.stdout.write(`${line}\n`);
    }
    rendered = lines.length;
  };

  return new Promise((resolve, reject) => {
    readline.emitKeypressEvents(process.stdin);
    const wasRaw = process.stdin.isRaw === true;
    process.stdin.setRawMode(true);
    process.stdin.resume();
    process.stdout.write('\x1b[?25l');

    const cleanup = () => {
      process.stdin.removeListener('keypress', onKeypress);
      process.stdin.setRawMode(wasRaw);
      process.stdin.pause();
      process.stdout.write('\x1b[?25h');
    };

    const finish = (error) => {
      cleanup();
      if (error) {
        reject(error);
        return;
      }
      process.stdout.write('\n');
      resolve([...state.selected]);
    };

    const onKeypress = (_str, key) => {
      if (!key) return;
      if (key.ctrl && key.name === 'c') {
        finish(new UsageError('Installation cancelled.'));
        return;
      }
      if (key.name === 'escape' || key.name === 'q') {
        finish(new UsageError('Installation cancelled.'));
        return;
      }
      if (key.name === 'up') {
        move(state, -1, hosts.length);
        state.message = '';
        draw();
        return;
      }
      if (key.name === 'down') {
        move(state, 1, hosts.length);
        state.message = '';
        draw();
        return;
      }
      if (key.name === 'space') {
        toggle(state, state.index);
        state.message = '';
        draw();
        return;
      }
      if (key.name === 'a') {
        toggleAll(state, hosts);
        state.message = '';
        draw();
        return;
      }
      if (key.name === 'return') {
        if (state.selected.size === 0) {
          state.message = 'Select at least one host (Space), then press Enter.';
          draw();
          return;
        }
        finish();
      }
    };

    process.stdin.on('keypress', onKeypress);
    draw();
  });
}

async function confirmYesNo(question, defaultYes = false) {
  if (!process.stdin.isTTY) return defaultYes;
  const rl = readline.createInterface({ input: process.stdin, output: process.stdout });
  const suffix = defaultYes ? ' [Y/n] ' : ' [y/N] ';
  try {
    const answer = await new Promise((resolve) => rl.question(`${question}${suffix}`, resolve));
    const normalized = String(answer).trim().toLowerCase();
    if (!normalized) return defaultYes;
    return normalized === 'y' || normalized === 'yes';
  } finally {
    rl.close();
  }
}

module.exports = { createState, move, toggle, toggleAll, renderLines, selectHosts, confirmYesNo };
