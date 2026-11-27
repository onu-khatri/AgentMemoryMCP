'use strict';

const { execFileSync } = require('node:child_process');

function checkPlatform() {
  if (process.platform !== 'win32') {
    return { ok: false, detail: 'This installer supports Windows only.' };
  }
  if (process.arch !== 'x64') {
    return { ok: false, detail: `This installer supports x64 only (detected ${process.arch}).` };
  }
  return { ok: true, detail: 'Windows x64' };
}

function checkDotNetRuntime() {
  let output;
  try {
    output = execFileSync('dotnet', ['--list-runtimes'], {
      encoding: 'utf8',
      windowsHide: true,
      stdio: ['ignore', 'pipe', 'pipe']
    });
  } catch {
    return {
      ok: false,
      detail: 'The dotnet CLI was not found. Install the .NET 10 ASP.NET Core Runtime (x64): https://dotnet.microsoft.com/download/dotnet/10.0'
    };
  }

  const missing = [];
  if (!/^Microsoft\.NETCore\.App 10\.\d/m.test(output)) {
    missing.push('Microsoft.NETCore.App 10.x');
  }
  if (!/^Microsoft\.AspNetCore\.App 10\.\d/m.test(output)) {
    missing.push('Microsoft.AspNetCore.App 10.x');
  }
  if (missing.length > 0) {
    return {
      ok: false,
      detail: `Missing .NET runtime: ${missing.join(' and ')}. Install the .NET 10 ASP.NET Core Runtime (x64): https://dotnet.microsoft.com/download/dotnet/10.0`
    };
  }

  return { ok: true, detail: 'Microsoft.NETCore.App 10.x and Microsoft.AspNetCore.App 10.x' };
}

module.exports = { checkPlatform, checkDotNetRuntime };
