import { ChangeDetectionStrategy, Component, DestroyRef, EventEmitter, Input, Output, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, switchMap } from 'rxjs';
import { TranslatePipe } from '../core/i18n/translate.pipe';
import { ApiService } from '../core/services/api.service';

export interface Icd10Code {
  code: string;
  title: string;
  localTitle?: string | null;
}

/**
 * ICD-10 typeahead: search by code ("J18") or words ("pneumonia"); picking a result emits the code
 * and its title. Keyboard: ↑/↓ to move, Enter to pick, Esc to close.
 */
@Component({
  selector: 'hms-icd10-picker',
  standalone: true,
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="position-relative">
      <div class="input-group input-group-sm">
        <span class="input-group-text">ICD-10</span>
        <input type="text" class="form-control" [id]="inputId" autocomplete="off"
               [placeholder]="placeholder || ('icd.search' | t)" [value]="display()"
               (input)="onInput($any($event.target).value)" (keydown)="onKey($event)" (blur)="close()"
               role="combobox" [attr.aria-expanded]="results().length > 0" aria-autocomplete="list" />
        @if (code) {
          <button type="button" class="btn btn-outline-secondary" (mousedown)="clear($event)" [title]="'icd.clear' | t" [attr.aria-label]="'icd.clear' | t">
            <i class="ri-close-line"></i>
          </button>
        }
      </div>
      @if (results().length) {
        <div class="list-group position-absolute w-100 shadow picker" role="listbox">
          @for (r of results(); track r.code; let i = $index) {
            <button type="button" class="list-group-item list-group-item-action py-1" role="option"
                    [class.active]="i === active()" (mousedown)="pick(r, $event)">
              <strong class="me-2">{{ r.code }}</strong><span class="small">{{ r.title }}</span>
            </button>
          }
        </div>
      }
    </div>
  `,
  styles: [`.picker { z-index: 30; max-height: 240px; overflow-y: auto; }`],
})
export class Icd10PickerComponent {
  private readonly api = inject(ApiService);
  private readonly destroyRef = inject(DestroyRef);

  @Input() code: string | null = null;
  @Input() title: string | null = null;
  @Input() placeholder = '';
  @Input() inputId = 'icd10-' + Math.random().toString(36).slice(2, 8);
  @Output() codeChange = new EventEmitter<string | null>();
  @Output() picked = new EventEmitter<Icd10Code | null>();

  readonly results = signal<Icd10Code[]>([]);
  readonly active = signal(0);
  readonly typed = signal<string | null>(null);
  private readonly terms$ = new Subject<string>();

  constructor() {
    this.terms$
      .pipe(
        map((t) => t.trim()),
        debounceTime(200),
        distinctUntilChanged(),
        switchMap((t) =>
          t.length < 2
            ? of([] as Icd10Code[])
            : this.api.get<{ data?: Icd10Code[] }>('icd10', { q: t, take: '12' }).pipe(
                map((r) => r.data ?? []),
                catchError(() => of([] as Icd10Code[])),
              ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((list) => {
        this.results.set(list);
        this.active.set(0);
      });
  }

  display(): string {
    if (this.typed() !== null) return this.typed()!;
    return this.code ? `${this.code}${this.title ? ' – ' + this.title : ''}` : '';
  }

  onInput(value: string): void {
    this.typed.set(value);
    this.terms$.next(value);
  }

  onKey(e: KeyboardEvent): void {
    const n = this.results().length;
    if (e.key === 'ArrowDown' && n) {
      e.preventDefault();
      this.active.set((this.active() + 1) % n);
    } else if (e.key === 'ArrowUp' && n) {
      e.preventDefault();
      this.active.set((this.active() - 1 + n) % n);
    } else if (e.key === 'Enter' && n) {
      e.preventDefault();
      this.pick(this.results()[this.active()]);
    } else if (e.key === 'Escape') {
      this.close();
    }
  }

  pick(r: Icd10Code, e?: Event): void {
    e?.preventDefault();
    this.code = r.code;
    this.title = r.title;
    this.typed.set(null);
    this.results.set([]);
    this.codeChange.emit(r.code);
    this.picked.emit(r);
  }

  clear(e: Event): void {
    e.preventDefault();
    this.code = null;
    this.title = null;
    this.typed.set(null);
    this.results.set([]);
    this.codeChange.emit(null);
    this.picked.emit(null);
  }

  close(): void {
    setTimeout(() => {
      this.results.set([]);
      this.typed.set(null);
    }, 150);
  }
}
