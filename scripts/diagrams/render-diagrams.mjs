// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

// Exports every Mermaid diagram in docs/**/*.md to docs/images/diagrams/<name>.svg.
//
// A diagram is declared by a marker comment placed directly above its fenced block:
//
//     <!-- diagram: evaluation-sequence -->
//     ```mermaid
//     sequenceDiagram
//         ...
//     ```
//
// Usage (run from scripts/diagrams after `npm ci`):
//   node render-diagrams.mjs             Render every diagram and write the SVG files.
//   node render-diagrams.mjs --validate  Render every diagram to a temporary folder only. Proves that the
//                                        Mermaid syntax is valid; writes nothing under docs/.
//   node render-diagrams.mjs --check     Verify, without a browser, that every diagram has an SVG export
//                                        generated from its current source and that no orphan SVG exists.
//
// Rendering needs a Chromium based browser. Set PUPPETEER_EXECUTABLE_PATH to a Chrome or Edge executable,
// or let Puppeteer use the browser it downloaded.

import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const scriptDir = dirname(fileURLToPath(import.meta.url));
const repoRoot = resolve(scriptDir, '..', '..');
const docsDir = join(repoRoot, 'docs');
const outDir = join(docsDir, 'images', 'diagrams');
const mmdcCli = join(scriptDir, 'node_modules', '@mermaid-js', 'mermaid-cli', 'src', 'cli.js');
const mermaidConfig = join(scriptDir, 'mermaid-config.json');
const skippedDirs = new Set(['api', '_site', 'images', 'node_modules', 'obj', 'bin']);
const markerPattern = /^\s*<!--\s*diagram:\s*([a-z0-9][a-z0-9-]*)\s*-->\s*$/;
const fencePattern = /^\s*```mermaid\s*$/;
const closingFencePattern = /^\s*```\s*$/;
const hashPattern = /source-sha256:\s*([0-9a-f]{64})/;

const args = new Set(process.argv.slice(2));
const mode = args.has('--check') ? 'check' : args.has('--validate') ? 'validate' : 'render';
const problems = [];

function* markdownFiles(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (entry.isDirectory()) {
      if (!skippedDirs.has(entry.name)) {
        yield* markdownFiles(join(dir, entry.name));
      }
    } else if (entry.name.toLowerCase().endsWith('.md')) {
      yield join(dir, entry.name);
    }
  }
}

function normalize(source) {
  return source.replace(/\r\n/g, '\n').replace(/\s+$/, '') + '\n';
}

function hashOf(source) {
  return createHash('sha256').update(normalize(source), 'utf8').digest('hex');
}

function loadDiagrams() {
  const diagrams = [];
  for (const file of markdownFiles(docsDir)) {
    const lines = readFileSync(file, 'utf8').split(/\r?\n/);
    const where = (index) => `${relative(repoRoot, file).replaceAll('\\', '/')}:${index + 1}`;
    let pendingName = null;
    let pendingLine = -1;
    for (let i = 0; i < lines.length; i++) {
      const line = lines[i];
      // Skip fenced blocks that are not diagrams (for example an example shown inside a four-backtick fence).
      const openFence = /^\s*(`{3,})\s*([^\s`]*)\s*$/.exec(line);
      if (openFence && !(openFence[1].length === 3 && openFence[2] === 'mermaid')) {
        const closing = new RegExp('^\\s*`{' + openFence[1].length + ',}\\s*$');
        for (i = i + 1; i < lines.length && !closing.test(lines[i]); i++) {
          // consume the block
        }
        continue;
      }
      const marker = markerPattern.exec(line);
      if (marker) {
        if (pendingName) {
          problems.push(`${where(pendingLine)}: diagram marker '${pendingName}' is not followed by a mermaid block`);
        }
        pendingName = marker[1];
        pendingLine = i;
        continue;
      }
      if (fencePattern.test(line)) {
        if (!pendingName) {
          problems.push(`${where(i)}: mermaid block without a preceding <!-- diagram: name --> marker`);
        }
        const body = [];
        let closed = false;
        for (i = i + 1; i < lines.length; i++) {
          if (closingFencePattern.test(lines[i])) {
            closed = true;
            break;
          }
          body.push(lines[i]);
        }
        if (!closed) {
          problems.push(`${where(pendingLine >= 0 ? pendingLine : i)}: unterminated mermaid block`);
        }
        if (pendingName) {
          diagrams.push({ name: pendingName, location: where(pendingLine), source: normalize(body.join('\n')) });
        }
        pendingName = null;
        pendingLine = -1;
        continue;
      }
      if (pendingName && line.trim() !== '') {
        problems.push(`${where(pendingLine)}: diagram marker '${pendingName}' is not followed by a mermaid block`);
        pendingName = null;
        pendingLine = -1;
      }
    }
    if (pendingName) {
      problems.push(`${where(pendingLine)}: diagram marker '${pendingName}' is not followed by a mermaid block`);
    }
  }

  const seen = new Map();
  for (const diagram of diagrams) {
    if (seen.has(diagram.name)) {
      problems.push(`${diagram.location}: duplicate diagram name '${diagram.name}' (also at ${seen.get(diagram.name)})`);
    }
    seen.set(diagram.name, diagram.location);
  }
  return diagrams;
}

function finalizeSvg(svgText, hash) {
  let svg = svgText.replace(/\r\n/g, '\n').trim();
  const open = /<svg\b[^>]*>/.exec(svg);
  if (!open) {
    throw new Error('the renderer did not produce an <svg> element');
  }
  let tag = open[0];
  const viewBox = /viewBox="([-\d.\s]+)"/.exec(tag);
  if (viewBox) {
    const [, , width, height] = viewBox[1].trim().split(/\s+/).map(Number);
    // Mermaid emits width="100%", which gives <img> elements no intrinsic size. Use the real size instead.
    tag = /\bwidth="[^"]*"/.test(tag)
      ? tag.replace(/\bwidth="[^"]*"/, `width="${Math.ceil(width)}"`)
      : tag.replace(/<svg\b/, `<svg width="${Math.ceil(width)}"`);
    tag = /\bheight="[^"]*"/.test(tag)
      ? tag.replace(/\bheight="[^"]*"/, `height="${Math.ceil(height)}"`)
      : tag.replace(/<svg\b/, `<svg height="${Math.ceil(height)}"`);
  }
  svg = svg.replace(open[0], tag);
  return `<!-- Generated by scripts/diagrams/render-diagrams.mjs from the Mermaid source in the docs. Do not edit. source-sha256: ${hash} -->\n${svg}\n`;
}

function renderDiagram(diagram, workDir, puppeteerConfigFile) {
  const input = join(workDir, `${diagram.name}.mmd`);
  const output = join(workDir, `${diagram.name}.svg`);
  writeFileSync(input, diagram.source, 'utf8');
  try {
    execFileSync(
      process.execPath,
      [mmdcCli, '-i', input, '-o', output, '-c', mermaidConfig, '-p', puppeteerConfigFile, '-b', 'white', '--quiet'],
      { stdio: ['ignore', 'inherit', 'inherit'] });
  } catch (error) {
    throw new Error(`${diagram.location}: diagram '${diagram.name}' failed to render (${error.message.split('\n')[0]})`);
  }
  return finalizeSvg(readFileSync(output, 'utf8'), hashOf(diagram.source));
}

function createPuppeteerConfig(workDir) {
  const config = { args: ['--no-sandbox', '--disable-gpu'] };
  const executablePath = process.env.PUPPETEER_EXECUTABLE_PATH || process.env.CHROME_PATH;
  if (executablePath) {
    // A regular Chrome/Edge build does not support the old headless mode that mermaid-cli requests by default.
    config.executablePath = executablePath;
    config.headless = true;
  }
  const file = join(workDir, 'puppeteer-config.json');
  writeFileSync(file, JSON.stringify(config), 'utf8');
  return file;
}

function committedExports() {
  return existsSync(outDir) ? readdirSync(outDir).filter((name) => name.toLowerCase().endsWith('.svg')) : [];
}

function runCheck(diagrams) {
  const expected = new Set(diagrams.map((diagram) => `${diagram.name}.svg`));
  for (const diagram of diagrams) {
    const svgPath = join(outDir, `${diagram.name}.svg`);
    if (!existsSync(svgPath)) {
      problems.push(`${diagram.location}: missing export docs/images/diagrams/${diagram.name}.svg (run 'npm run render')`);
      continue;
    }
    const recorded = hashPattern.exec(readFileSync(svgPath, 'utf8'));
    if (!recorded || recorded[1] !== hashOf(diagram.source)) {
      problems.push(`${diagram.location}: docs/images/diagrams/${diagram.name}.svg is out of date (run 'npm run render')`);
    }
  }
  for (const name of committedExports()) {
    if (!expected.has(name)) {
      problems.push(`docs/images/diagrams/${name}: orphan export without a diagram in the docs (run 'npm run render')`);
    }
  }
}

function runRender(diagrams) {
  if (!existsSync(mmdcCli)) {
    throw new Error("mermaid-cli is not installed. Run 'npm ci' in scripts/diagrams first.");
  }
  const workDir = mkdtempSync(join(tmpdir(), 'rulesengine-diagrams-'));
  try {
    const puppeteerConfigFile = createPuppeteerConfig(workDir);
    if (mode === 'render') {
      mkdirSync(outDir, { recursive: true });
    }
    for (const diagram of diagrams) {
      const svg = renderDiagram(diagram, workDir, puppeteerConfigFile);
      if (mode === 'render') {
        writeFileSync(join(outDir, `${diagram.name}.svg`), svg, 'utf8');
      }
      console.log(`${mode === 'render' ? 'rendered' : 'valid   '} ${diagram.name} (${diagram.location})`);
    }
    if (mode === 'render') {
      const expected = new Set(diagrams.map((diagram) => `${diagram.name}.svg`));
      for (const name of committedExports()) {
        if (!expected.has(name)) {
          rmSync(join(outDir, name));
          console.log(`removed  orphan ${name}`);
        }
      }
    }
  } finally {
    rmSync(workDir, { recursive: true, force: true });
  }
}

try {
  const diagrams = loadDiagrams();
  if (problems.length === 0) {
    if (mode === 'check') {
      runCheck(diagrams);
    } else {
      runRender(diagrams);
    }
  }
  if (problems.length > 0) {
    for (const problem of problems) {
      console.error(`error: ${problem}`);
    }
    process.exit(1);
  }
  console.log(`${diagrams.length} diagram(s) ${mode === 'check' ? 'are up to date' : mode === 'validate' ? 'validated' : 'exported'}.`);
} catch (error) {
  console.error(`error: ${error.message}`);
  process.exit(1);
}
