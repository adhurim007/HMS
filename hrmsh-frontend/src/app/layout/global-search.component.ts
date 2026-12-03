import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  ViewChild,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { Subject, catchError, debounceTime, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';
import { ApiService } from '../core/services/api.service';
import { TranslatePipe } from '../core/i18n/translate.pipe';

interface SearchResult {
  type: 'patient' | 'invoice' | string;
  id: number;
  title: string;
  subtitle?: string | null;
  route: string;
}

interface ApiResponse<T> {
  success: boolean;
  data?: T | null;
}

/**
 * Command palette: Ctrl+K (Cmd+K on Mac) or "/" opens a quick search over patients (name, MRN, phone)
 * and invoices (number). Arrow keys move, Enter opens, Esc closes.
 */
@Component({
    selector: 'app-global-search',
    imports: [TranslatePipe],
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <button type="button" class="hms-search-trigger" (click)="open()" [attr.aria-label]="'layout.search' | t">
      <i class="ri-search-line" aria-hidden="true"></i>
      <span class="hms-search-placeholder">{{ 'layout.search' | t }}</span>
      <kbd class="hms-kbd">Ctrl K</kbd>
    </button>

    @if (isOpen()) {
      <div class="gs-backdrop" (click)="close()"></div>
      <div class="gs-panel card shadow-lg" role="dialog" [attr.aria-label]="'common.search' | t">
        <div class="card-header p-2 d-flex align-items-center gap-2">
          <i class="ri-search-line fs-18 text-muted ms-1"></i>
          <input
            #input
            type="text"
            class="form-control border-0 shadow-none fs-15"
            [placeholder]="'search.placeholder' | t"
            [value]="term()"
            (input)="onInput($any($event.target).value)"
            (keydown)="onKeydown($event)"
            [attr.aria-label]="'common.search' | t"
            autocomplete="off"
          />
          @if (loading()) {
            <span class="spinner-border spinner-border-sm text-primary me-2" role="status"></span>
          }
          <kbd class="me-1">Esc</kbd>
        </div>
        <div class="gs-results">
          @if (term().trim().length < 2) {
            <p class="text-muted text-center my-4 small">{{ 'search.minChars' | t }}</p>
          } @else if (!loading() && results().length === 0) {
            <p class="text-muted text-center my-4 small">{{ 'search.noMatches' | t: { term: term() } }}</p>
          }
          @for (r of results(); track r.type + r.id; let i = $index) {
            <button
              type="button"
              class="gs-item"
              [class.active]="i === activeIndex()"
              (mouseenter)="activeIndex.set(i)"
              (click)="go(r)"
            >
              <span class="avatar-xs flex-shrink-0">
                <span class="avatar-title rounded fs-15"
                      [class]="r.type === 'invoice' ? 'bg-warning-subtle text-warning' : 'bg-primary-subtle text-primary'">
                  <i [class]="r.type === 'invoice' ? 'ri-bill-line' : 'ri-user-3-line'"></i>
                </span>
              </span>
              <span class="flex-grow-1 text-start min-w-0">
                <span class="d-block fw-medium text-truncate">{{ r.title }}</span>
                @if (r.subtitle) {
                  <small class="d-block text-muted text-truncate">{{ r.subtitle }}</small>
                }
              </span>
              <small class="text-muted text-uppercase">{{ (r.type === 'invoice' ? 'search.type.invoice' : 'search.type.patient') | t }}</small>
            </button>
          }
        </div>
      </div>
    }
  `,
    styles: [
        `
      kbd { font-size: 10px; padding: 1px 5px; }
      .gs-backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.35); z-index: 1060; }
      .gs-panel {
        position: fixed; top: 12vh; left: 50%; transform: translateX(-50%);
        width: min(640px, 94vw); z-index: 1061; margin: 0;
      }
      .gs-results { max-height: 55vh; overflow-y: auto; padding: 4px; }
      .gs-item {
        display: flex; align-items: center; gap: 12px; width: 100%;
        padding: 8px 10px; border: 0; border-radius: 6px; background: transparent;
      }
      .gs-item.active { background: var(--vz-primary-bg-subtle, #eef1ff); }
      .min-w-0 { min-width: 0; }
    `,
    ]
})
export class GlobalSearchComponent {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  @ViewChild('input') inputRef?: ElementRef<HTMLInputElement>;

  readonly isOpen = signal(false);
  readonly term = signal('');
  readonly loading = signal(false);
  readonly results = signal<SearchResult[]>([]);
  readonly activeIndex = signal(0);

  private readonly terms$ = new Subject<string>();

  constructor() {
    this.terms$
      .pipe(
        map((t) => t.trim()),
        debounceTime(250),
        distinctUntilChanged(),
        tap((t) => this.loading.set(t.length >= 2)),
        switchMap((t) =>
          t.length < 2
            ? of<SearchResult[]>([])
            : this.api.get<ApiResponse<SearchResult[]>>('search', { q: t }).pipe(
                map((r) => r.data ?? []),
                catchError(() => of<SearchResult[]>([])),
              ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((list) => {
        this.loading.set(false);
        this.results.set(list);
        this.activeIndex.set(0);
      });
  }

  @HostListener('document:keydown', ['$event'])
  onGlobalKeydown(e: KeyboardEvent): void {
    const target = e.target as HTMLElement | null;
    const typing = !!target && (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.isContentEditable);
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      this.isOpen() ? this.close() : this.open();
    } else if (e.key === '/' && !typing && !this.isOpen()) {
      e.preventDefault();
      this.open();
    }
  }

  open(): void {
    this.isOpen.set(true);
    setTimeout(() => this.inputRef?.nativeElement.focus());
  }

  close(): void {
    this.isOpen.set(false);
  }

  onInput(value: string): void {
    this.term.set(value);
    this.terms$.next(value);
  }

  onKeydown(e: KeyboardEvent): void {
    const count = this.results().length;
    if (e.key === 'Escape') {
      this.close();
    } else if (e.key === 'ArrowDown' && count) {
      e.preventDefault();
      this.activeIndex.set((this.activeIndex() + 1) % count);
    } else if (e.key === 'ArrowUp' && count) {
      e.preventDefault();
      this.activeIndex.set((this.activeIndex() - 1 + count) % count);
    } else if (e.key === 'Enter' && count) {
      e.preventDefault();
      this.go(this.results()[this.activeIndex()]);
    }
  }

  go(r: SearchResult): void {
    this.close();
    this.term.set('');
    this.results.set([]);
    this.router.navigateByUrl(r.route);
  }
}
