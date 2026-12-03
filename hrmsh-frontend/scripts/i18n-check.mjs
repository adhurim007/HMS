// Translation check: npm run i18n:check
//  1. keys present in one language but not the other (sq is the primary language, en the second);
//  2. keys used in code ('key' | t, i18n.t('key')) that exist in no dictionary;
//  3. per file, the visible texts still written directly in templates (not yet translated).
// Exits with code 1 when 1 or 2 find something, so it can run in CI.
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';

const root = new URL('..', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const appDir = join(root, 'src', 'app');
const localesDir = join(appDir, 'core', 'i18n', 'locales');
const langs = ['sq', 'en'];
const dicts = Object.fromEntries(langs.map((l) => [l, JSON.parse(readFileSync(join(localesDir, `${l}.json`), 'utf8'))]));

const files = [];
(function walk(dir) {
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) walk(p);
    else if (/\.(html|ts)$/.test(name) && !name.endsWith('.spec.ts')) files.push(p);
  }
})(appDir);

let problems = 0;

// 1. Same keys in every language
for (const a of langs) {
  for (const b of langs) {
    if (a === b) continue;
    const missing = Object.keys(dicts[a]).filter((k) => !(k in dicts[b]));
    if (missing.length) {
      problems += missing.length;
      console.log(`\n✗ ${missing.length} key(s) in ${a}.json missing from ${b}.json:`);
      missing.slice(0, 40).forEach((k) => console.log(`   ${k}`));
    }
  }
}

// 2. Keys used in code but defined nowhere
const used = new Map();
const keyPatterns = [/'([a-z][\w-]*(?:\.[\w-]+)+)'\s*\|\s*t\b/g, /\bi18n\.t\(\s*'([a-z][\w-]*(?:\.[\w-]+)+)'/g, /\bt\(\s*'([a-z][\w-]*(?:\.[\w-]+)+)'/g];
for (const f of files) {
  const text = readFileSync(f, 'utf8');
  for (const re of keyPatterns) for (const m of text.matchAll(re)) used.set(m[1], relative(root, f));
}
const undefinedKeys = [...used].filter(([k]) => !langs.some((l) => k in dicts[l]));
if (undefinedKeys.length) {
  problems += undefinedKeys.length;
  console.log(`\n✗ ${undefinedKeys.length} key(s) used in code but not defined:`);
  undefinedKeys.slice(0, 60).forEach(([k, f]) => console.log(`   ${k}   (${f})`));
}

// 3. Texts still hard-coded in templates (heuristic: visible text nodes and user-facing attributes)
function templatesOf(file) {
  const text = readFileSync(file, 'utf8');
  if (file.endsWith('.html')) return [text];
  return [...text.matchAll(/template:\s*`([\s\S]*?)`/g)].map((m) => m[1]);
}
/** Removes "@if (…)", "@for (…)" etc. including nested parentheses, plus the block braces. */
function stripControlFlow(tpl) {
  let out = '';
  for (let i = 0; i < tpl.length; ) {
    const m = /^@(else if|if|for|switch|case|defer)\s*\(/.exec(tpl.slice(i, i + 20));
    if (m) {
      let depth = 0;
      let j = i + m[0].length - 1;
      for (; j < tpl.length; j++) {
        if (tpl[j] === '(') depth++;
        else if (tpl[j] === ')' && --depth === 0) break;
      }
      i = j + 1;
      out += ' ';
      continue;
    }
    out += tpl[i++];
  }
  return out.replace(/@(else|default|empty)\b/g, ' ').replace(/[{}]/g, ' ');
}

const report = [];
for (const f of files) {
  let count = 0;
  for (const tpl of templatesOf(f)) {
    const cleaned = stripControlFlow(
      tpl
        .replace(/<!--[\s\S]*?-->/g, '')
        .replace(/<(script|style)[\s\S]*?<\/\1>/g, '')
        .replace(/\{\{[\s\S]*?\}\}/g, ' '),
    );
    for (const m of cleaned.matchAll(/>([^<>]+)</g)) {
      const t = m[1].replace(/&[a-z]+;|&#\d+;/g, ' ').trim();
      if (/[A-Za-zËëÇç]{2,}/.test(t) && !/^[{}\s;]*$/.test(t)) count++;
    }
    for (const m of cleaned.matchAll(/\s(placeholder|title|aria-label|alt)="([^"{]*[A-Za-z]{2,}[^"]*)"/g)) count++;
  }
  if (count) report.push([relative(appDir, f).replace(/\\/g, '/'), count]);
}
report.sort((a, b) => b[1] - a[1]);
const total = report.reduce((s, [, c]) => s + c, 0);
console.log(`\nHard-coded texts still to translate: ${total} in ${report.length} file(s)`);
report.slice(0, 60).forEach(([f, c]) => console.log(`   ${String(c).padStart(4)}  ${f}`));

console.log(`\nKeys: ${langs.map((l) => `${l} ${Object.keys(dicts[l]).length}`).join(', ')}`);
if (problems) {
  console.log(`\n${problems} problem(s) found.`);
  process.exit(1);
}
console.log('\n✓ Dictionaries are consistent.');
