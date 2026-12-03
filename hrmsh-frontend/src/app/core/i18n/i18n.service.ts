import { Injectable, signal } from '@angular/core';
import { map } from 'rxjs/operators';
import { ApiService } from '../services/api.service';
import sq from './locales/sq.json';
import en from './locales/en.json';

export type LangCode = 'sq' | 'en';
export type TranslationParams = Record<string, string | number | null | undefined>;

/** Albanian is the primary language; English is the second. Add a language here and a locales/<code>.json. */
export const SUPPORTED_LANGS: ReadonlyArray<{ code: LangCode; label: string; name: string; locale: string }> = [
  { code: 'sq', label: 'SQ', name: 'Shqip', locale: 'sq' },
  { code: 'en', label: 'EN', name: 'English', locale: 'en-US' },
];

const DEFAULT_LANG: LangCode = 'sq';
const STORAGE_KEY = 'lang';
const DICTIONARIES: Record<LangCode, Record<string, string>> = { sq, en };

/** The language chosen in this browser (Albanian until the user picks another). */
export function storedLang(): LangCode {
  const saved = typeof localStorage !== 'undefined' ? localStorage.getItem(STORAGE_KEY) : null;
  return SUPPORTED_LANGS.some((l) => l.code === saved) ? (saved as LangCode) : DEFAULT_LANG;
}

/** Translation outside components and services (plain functions, error helpers): built-in texts only. */
export function tr(key: string, params?: TranslationParams | null): string {
  const lang = storedLang();
  const text = DICTIONARIES[lang][key] ?? DICTIONARIES[DEFAULT_LANG][key] ?? DICTIONARIES.en[key] ?? key;
  return params ? text.replace(/\{(\w+)\}/g, (m, name: string) => (params[name] == null ? m : String(params[name]))) : text;
}

/** Angular locale id for dates, numbers and currency in the chosen language. */
export function storedLocale(): string {
  return SUPPORTED_LANGS.find((l) => l.code === storedLang())?.locale ?? 'sq';
}

/**
 * UI translations. Texts live in locales/sq.json and locales/en.json (same keys in both);
 * an administrator can override any of them from Administration › Localization (loaded from the API).
 *
 *   {{ 'patients.title' | t }}
 *   {{ 'dashboard.greeting.morning' | t: { name: userName } }}   →  "Mirëmëngjes, {name}"
 */
@Injectable({ providedIn: 'root' })
export class I18nService {
  private readonly current = signal<LangCode>(storedLang());
  private readonly overrides = signal<Partial<Record<LangCode, Record<string, string>>>>({});

  constructor(private readonly api: ApiService) {
    document.documentElement.lang = this.current();
    this.loadFromApi(this.current());
  }

  get lang(): LangCode {
    return this.current();
  }

  setLang(lang: string): void {
    if (!SUPPORTED_LANGS.some((l) => l.code === lang) || lang === this.current()) return;
    localStorage.setItem(STORAGE_KEY, lang);
    // Reload so dates, numbers and the texts the server builds (dashboards, PDFs, messages) switch too.
    location.reload();
  }

  t(key: string, params?: TranslationParams | null): string {
    const lang = this.current();
    const text =
      this.overrides()[lang]?.[key] ?? DICTIONARIES[lang][key] ?? DICTIONARIES[DEFAULT_LANG][key] ?? DICTIONARIES.en[key] ?? key;
    if (!params) return text;
    return text.replace(/\{(\w+)\}/g, (match, name: string) => {
      const value = params[name];
      return value === null || value === undefined ? match : String(value);
    });
  }

  /** True when the key exists, so callers can fall back to server-provided text. */
  has(key: string): boolean {
    return key in DICTIONARIES[this.current()] || key in DICTIONARIES.en;
  }

  private loadFromApi(lang: LangCode): void {
    this.api
      .get<{ success?: boolean; data?: Record<string, string>; Data?: Record<string, string> }>(`Localization/${lang}`)
      .pipe(map((r) => r.data ?? r.Data ?? {}))
      .subscribe({
        next: (dict) => this.overrides.update((o) => ({ ...o, [lang]: dict })),
        error: () => {
          // Offline or not signed in yet: the built-in texts are used.
        },
      });
  }
}
