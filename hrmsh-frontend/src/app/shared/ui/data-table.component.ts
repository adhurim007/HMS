import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  Directive,
  TemplateRef,
  computed,
  contentChild,
  contentChildren,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { EmptyStateComponent } from './empty-state.component';
import { SkeletonComponent } from './skeleton.component';

export interface TableColumn {
  /** Row property to show (dotted paths allowed), or the id of an `hmsCell` template. */
  key: string;
  label: string;
  sortable?: boolean;
  align?: 'start' | 'center' | 'end';
  width?: string;
  /**
   * Where the column goes in the phone card:
   * 'title' bold first line · 'subtitle' under the title · 'badge' top right ·
   * 'meta' a "label: value" line (default) · 'hidden' not shown on phones.
   */
  mobile?: 'title' | 'subtitle' | 'badge' | 'meta' | 'hidden';
}

export interface SortState {
  key: string;
  desc: boolean;
}

/** Custom cell: <ng-template hmsCell="name" let-row>…</ng-template> */
@Directive({
    selector: 'ng-template[hmsCell]'
})
export class TableCellDirective {
  readonly key = input.required<string>({ alias: 'hmsCell' });
  readonly template = inject(TemplateRef);
}

/** Row actions (last column on desktop, under the card on phones): <ng-template hmsRowActions let-row>…</ng-template> */
@Directive({
    selector: 'ng-template[hmsRowActions]'
})
export class TableRowActionsDirective {
  readonly template = inject(TemplateRef);
}

const PHONE_QUERY = '(max-width: 767.98px)';

/**
 * One list component for the whole system: a sortable, paged table on desktop
 * and a list of cards on phones, with loading skeletons and an empty state.
 *
 * <hms-data-table [rows]="patients" [columns]="columns" [loading]="loading"
 *   [page]="page" [pageSize]="20" [total]="total" [sort]="sort"
 *   (pageChange)="load($event)" (sortChange)="onSort($event)" (rowClick)="open($event)">
 *   <ng-template hmsCell="fullName" let-row><strong>{{ row.fullName }}</strong></ng-template>
 *   <ng-template hmsRowActions let-row><button class="btn btn-sm btn-light">Hap</button></ng-template>
 * </hms-data-table>
 */
@Component({
  selector: 'hms-data-table',
  imports: [NgTemplateOutlet, EmptyStateComponent, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="hms-table-card">
      @if (loading() && !rows().length) {
        <hms-skeleton [rows]="skeletonRows()" />
      } @else if (!rows().length) {
        <hms-empty-state [title]="emptyTitle()" [text]="emptyText()" icon="ri-file-search-line">
          <ng-content select="[empty-action]" />
        </hms-empty-state>
      } @else if (isPhone()) {
        <ul class="hms-cards" [class.is-loading]="loading()">
          @for (row of rows(); track trackRow(row, $index)) {
            <li class="hms-card-row" [class.is-clickable]="clickable()" (click)="onRowClick(row, $event)">
              <div class="hms-card-row-head">
                <div class="hms-card-row-titles">
                  @for (col of titleCols(); track col.key) {
                    <span class="hms-card-row-title"><ng-container *ngTemplateOutlet="cell; context: { $implicit: row, col: col }" /></span>
                  }
                  @for (col of subtitleCols(); track col.key) {
                    <span class="hms-card-row-subtitle"><ng-container *ngTemplateOutlet="cell; context: { $implicit: row, col: col }" /></span>
                  }
                </div>
                @for (col of badgeCols(); track col.key) {
                  <span class="hms-card-row-badge"><ng-container *ngTemplateOutlet="cell; context: { $implicit: row, col: col }" /></span>
                }
              </div>
              @if (metaCols().length) {
                <dl class="hms-card-row-meta">
                  @for (col of metaCols(); track col.key) {
                    <div><dt>{{ col.label }}</dt><dd><ng-container *ngTemplateOutlet="cell; context: { $implicit: row, col: col }" /></dd></div>
                  }
                </dl>
              }
              @if (actions(); as a) {
                <div class="hms-card-row-actions" (click)="$event.stopPropagation()">
                  <ng-container *ngTemplateOutlet="a.template; context: { $implicit: row }" />
                </div>
              }
            </li>
          }
        </ul>
      } @else {
        <div class="hms-table-scroll">
          <table class="hms-table" [class.is-loading]="loading()">
            <thead>
              <tr>
                @for (col of columns(); track col.key) {
                  <th scope="col" [style.width]="col.width ?? null" [class]="'text-' + (col.align ?? 'start')"
                      [attr.aria-sort]="ariaSort(col)">
                    @if (col.sortable) {
                      <button type="button" class="hms-sort-btn" (click)="toggleSort(col)">
                        {{ col.label }}
                        <i [class]="sortIcon(col)" aria-hidden="true"></i>
                      </button>
                    } @else {
                      {{ col.label }}
                    }
                  </th>
                }
                @if (actions()) {
                  <th scope="col" class="text-end"><span class="visually-hidden">Veprime</span></th>
                }
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track trackRow(row, $index)) {
                <tr [class.is-clickable]="clickable()" (click)="onRowClick(row, $event)">
                  @for (col of columns(); track col.key) {
                    <td [class]="'text-' + (col.align ?? 'start')"><ng-container *ngTemplateOutlet="cell; context: { $implicit: row, col: col }" /></td>
                  }
                  @if (actions(); as a) {
                    <td class="text-end hms-actions-cell" (click)="$event.stopPropagation()">
                      <ng-container *ngTemplateOutlet="a.template; context: { $implicit: row }" />
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      @if (total() > pageSize() && rows().length) {
        <nav class="hms-pager" aria-label="Faqet">
          <span class="hms-pager-info">{{ rangeLabel() }}</span>
          <div class="hms-pager-buttons">
            <button type="button" class="hms-pager-btn" [disabled]="page() <= 1" (click)="goTo(page() - 1)" aria-label="Faqja e mëparshme">
              <i class="ri-arrow-left-s-line" aria-hidden="true"></i>
            </button>
            @for (p of pageWindow(); track p) {
              <button type="button" class="hms-pager-btn" [class.is-active]="p === page()" [attr.aria-current]="p === page() ? 'page' : null" (click)="goTo(p)">{{ p }}</button>
            }
            <button type="button" class="hms-pager-btn" [disabled]="page() >= pageCount()" (click)="goTo(page() + 1)" aria-label="Faqja tjetër">
              <i class="ri-arrow-right-s-line" aria-hidden="true"></i>
            </button>
          </div>
        </nav>
      }
    </div>

    <ng-template #cell let-row let-col="col">
      @if (templateFor(col.key); as t) {
        <ng-container *ngTemplateOutlet="t; context: { $implicit: row }" />
      } @else {
        {{ valueOf(row, col.key) }}
      }
    </ng-template>
  `,
})
export class DataTableComponent<T extends object = Record<string, unknown>> {
  readonly rows = input<T[]>([]);
  readonly columns = input.required<TableColumn[]>();
  readonly loading = input(false);
  /** Row property used to track rows (default "id"). */
  readonly trackBy = input('id');
  readonly clickable = input(false);
  readonly sort = input<SortState | null>(null);
  readonly page = input(1);
  readonly pageSize = input(20);
  readonly total = input(0);
  readonly emptyTitle = input('Nuk ka të dhëna');
  readonly emptyText = input<string | null>(null);
  readonly skeletonRows = input(6);

  readonly sortChange = output<SortState>();
  readonly pageChange = output<number>();
  readonly rowClick = output<T>();

  private readonly cellTemplates = contentChildren(TableCellDirective);
  protected readonly actions = contentChild(TableRowActionsDirective);

  protected readonly isPhone = signal(typeof window !== 'undefined' && window.matchMedia(PHONE_QUERY).matches);

  protected readonly titleCols = computed(() => this.byRole('title', true));
  protected readonly subtitleCols = computed(() => this.byRole('subtitle'));
  protected readonly badgeCols = computed(() => this.byRole('badge'));
  protected readonly metaCols = computed(() =>
    this.columns().filter((c, i) => (c.mobile ?? (i === 0 && !this.hasRole('title') ? 'title' : 'meta')) === 'meta'),
  );

  protected readonly pageCount = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));
  protected readonly pageWindow = computed(() => {
    const count = this.pageCount();
    const start = Math.max(1, Math.min(this.page() - 2, count - 4));
    return Array.from({ length: Math.min(5, count) }, (_, i) => start + i);
  });
  protected readonly rangeLabel = computed(() => {
    const from = (this.page() - 1) * this.pageSize() + 1;
    const to = Math.min(this.total(), from + this.rows().length - 1);
    return `${from}–${to} nga ${this.total().toLocaleString('sq-AL')}`;
  });

  constructor() {
    if (typeof window === 'undefined') return;
    const mq = window.matchMedia(PHONE_QUERY);
    const onChange = (e: MediaQueryListEvent) => this.isPhone.set(e.matches);
    mq.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => mq.removeEventListener('change', onChange));
  }

  protected templateFor(key: string): TemplateRef<unknown> | null {
    return this.cellTemplates().find((c) => c.key() === key)?.template ?? null;
  }

  protected valueOf(row: T, key: string): unknown {
    const value = key.split('.').reduce<unknown>((obj, k) => (obj == null ? obj : (obj as Record<string, unknown>)[k]), row);
    return value ?? '—';
  }

  protected trackRow(row: T, index: number): unknown {
    return (row as Record<string, unknown>)[this.trackBy()] ?? index;
  }

  protected onRowClick(row: T, event: Event): void {
    if (!this.clickable()) return;
    // Let links and buttons inside the row do their own thing.
    if ((event.target as HTMLElement).closest('a, button, input, select, label')) return;
    this.rowClick.emit(row);
  }

  protected toggleSort(col: TableColumn): void {
    const current = this.sort();
    this.sortChange.emit({ key: col.key, desc: current?.key === col.key ? !current.desc : false });
  }

  protected sortIcon(col: TableColumn): string {
    const s = this.sort();
    if (s?.key !== col.key) return 'ri-arrow-up-down-line hms-sort-idle';
    return s.desc ? 'ri-arrow-down-line' : 'ri-arrow-up-line';
  }

  protected ariaSort(col: TableColumn): string | null {
    const s = this.sort();
    if (!col.sortable) return null;
    if (s?.key !== col.key) return 'none';
    return s.desc ? 'descending' : 'ascending';
  }

  protected goTo(page: number): void {
    if (page >= 1 && page <= this.pageCount() && page !== this.page()) this.pageChange.emit(page);
  }

  private hasRole(role: TableColumn['mobile']): boolean {
    return this.columns().some((c) => c.mobile === role);
  }

  /** Columns with a phone role; the first column is the title when none is marked. */
  private byRole(role: TableColumn['mobile'], firstIsDefault = false): TableColumn[] {
    const cols = this.columns().filter((c) => c.mobile === role);
    if (!cols.length && firstIsDefault && this.columns().length && !this.columns()[0].mobile) {
      return [this.columns()[0]];
    }
    return cols;
  }
}
