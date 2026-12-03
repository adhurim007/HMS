// Adds translations to both dictionaries: node scripts/i18n-add.mjs <file.json>
// The input file maps each key to [english, albanian]:  { "patients.title": ["Patients", "Pacientët"] }
// Existing keys are overwritten; both dictionaries stay sorted.
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('..', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
const localesDir = join(root, 'src', 'app', 'core', 'i18n', 'locales');
const input = JSON.parse(readFileSync(process.argv[2], 'utf8'));

for (const [lang, index] of [['en', 0], ['sq', 1]]) {
  const file = join(localesDir, `${lang}.json`);
  const dict = JSON.parse(readFileSync(file, 'utf8'));
  for (const [key, pair] of Object.entries(input)) {
    if (!Array.isArray(pair) || pair.length !== 2) throw new Error(`"${key}" must be [english, albanian]`);
    dict[key] = pair[index];
  }
  const sorted = Object.fromEntries(Object.entries(dict).sort(([a], [b]) => a.localeCompare(b)));
  writeFileSync(file, JSON.stringify(sorted, null, 2) + '\n');
}
console.log(`Added/updated ${Object.keys(input).length} key(s) in en.json and sq.json`);
