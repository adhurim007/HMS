import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { BarChartComponent } from '../../shared/charts/bar-chart.component';
import { ValueFormat } from '../../shared/charts/chart-utils';
import { apiErrorMessage } from '../../core/utils/api-error';
import {
  ReportCenterService,
  ReportColumn,
  ReportDefinition,
  ReportResult,
  kindOf,
  periodOf,
} from './report-center.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

type Preset = 'thisMonth' | 'lastMonth' | 'last30' | 'thisYear' | 'custom';

const EUR = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const INT = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 0 });
const DEC = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 2 });
const PCT = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 });

function iso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/**
 * Report centre: pick a report, a period (and grouping where offered), see KPIs, a chart and the table,
 * and export the same report to Excel or PDF. The list only shows reports the user's roles may run.
 */
@Component({
    selector: 'app-report-center-page',
    imports: [CommonModule, FormsModule, BarChartComponent, TranslatePipe],
    templateUrl: './report-center.page.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    styles: [
        `
      .report-link { border-left: 3px solid transparent; }
      .report-link.active { border-left-color: var(--vz-primary); background: var(--vz-primary-bg-subtle, rgba(64, 81, 137, 0.08)); }
      .kpi-tile { background: var(--vz-secondary-bg); }
      .table-report thead th { position: sticky; top: 0; z-index: 1; cursor: pointer; white-space: nowrap; }
      .table-wrap { max-height: 560px; overflow: auto; }
      .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    `,
    ]
})
export class ReportCenterPage implements OnInit {
  private readonly service = inject(ReportCenterService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly catalog = signal<ReportDefinition[]>([]);
  readonly selected = signal<ReportDefinition | null>(null);
  readonly report = signal<ReportResult | null>(null);
  readonly loading = signal(false);
  readonly exporting = signal<'xlsx' | 'pdf' | null>(null);
  readonly error = signal<string | null>(null);
  readonly sortKey = signal<string | null>(null);
  readonly sortDesc = signal(true);

  preset: Preset = 'thisMonth';
  from = '';
  to = '';
  groupBy: string | null = null;

  readonly categories = computed(() => {
    const groups = new Map<string, ReportDefinition[]>();
    for (const r of this.catalog()) groups.set(r.category, [...(groups.get(r.category) ?? []), r]);
    return [...groups.entries()].map(([name, reports]) => ({ name, reports }));
  });

  readonly period = computed(() => periodOf(this.selected()?.periodMode ?? 'Range'));

  readonly rows = computed(() => {
    const r = this.report();
    if (!r) return [];
    const key = this.sortKey();
    if (!key) return r.rows;
    const dir = this.sortDesc() ? -1 : 1;
    return [...r.rows].sort((a, b) => {
      const x = a[key];
      const y = b[key];
      if (x == null && y == null) return 0;
      if (x == null) return 1;
      if (y == null) return -1;
      return (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), 'sq')) * dir;
    });
  });

  readonly chart = computed(() => {
    const r = this.report();
    const spec = r?.chart;
    if (!r || !spec || r.rows.length === 0) return null;
    const col = r.columns.find((c) => c.key === spec.valueKey);
    const rows = r.rows.filter((x) => typeof x[spec.valueKey] === 'number').slice(0, spec.maxBars || 12);
    if (rows.length === 0) return null;
    const kind = col ? kindOf(col.kind) : 'Decimal';
    const format: ValueFormat = kind === 'Money' ? 'currency' : kind === 'Percent' ? 'percent' : 'number';
    return {
      title: spec.title,
      labels: rows.map((x) => String(x[spec.labelKey] ?? '')),
      data: rows.map((x) => Number(x[spec.valueKey] ?? 0)),
      format,
      seriesName: col?.title ?? '',
    };
  });

  ngOnInit(): void {
    this.applyPreset('thisMonth');
    this.service
      .catalog()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (list) => {
          this.catalog.set(list);
          const wanted = this.route.snapshot.queryParamMap.get('r');
          const first = list.find((r) => r.key === wanted) ?? list[0];
          if (first) this.select(first);
        },
        error: (err) => this.error.set(apiErrorMessage(err)),
      });
  }

  select(def: ReportDefinition): void {
    this.selected.set(def);
    this.groupBy = def.groupBy[0]?.key ?? null;
    this.sortKey.set(null);
    this.report.set(null);
    this.router.navigate([], { relativeTo: this.route, queryParams: { r: def.key }, replaceUrl: true });
    this.run();
  }

  applyPreset(p: Preset): void {
    this.preset = p;
    const now = new Date();
    if (p === 'custom') return;
    if (p === 'thisMonth') {
      this.from = iso(new Date(now.getFullYear(), now.getMonth(), 1));
      this.to = iso(now);
    } else if (p === 'lastMonth') {
      this.from = iso(new Date(now.getFullYear(), now.getMonth() - 1, 1));
      this.to = iso(new Date(now.getFullYear(), now.getMonth(), 0));
    } else if (p === 'last30') {
      this.from = iso(new Date(now.getFullYear(), now.getMonth(), now.getDate() - 29));
      this.to = iso(now);
    } else if (p === 'thisYear') {
      this.from = iso(new Date(now.getFullYear(), 0, 1));
      this.to = iso(now);
    }
  }

  onPreset(p: Preset): void {
    this.applyPreset(p);
    if (p !== 'custom') this.run();
  }

  run(): void {
    const def = this.selected();
    if (!def) return;
    this.loading.set(true);
    this.error.set(null);
    this.service
      .run(def.key, this.params())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (r) => {
          this.loading.set(false);
          this.report.set(r);
        },
        error: (err) => {
          this.loading.set(false);
          this.report.set(null);
          this.error.set(apiErrorMessage(err));
        },
      });
  }

  export(format: 'xlsx' | 'pdf'): void {
    const def = this.selected();
    if (!def) return;
    this.exporting.set(format);
    this.service.export(def.key, this.params(), format).subscribe({
      next: (blob) => {
        this.exporting.set(null);
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `${def.key}-${this.to || iso(new Date())}.${format}`;
        a.click();
        setTimeout(() => URL.revokeObjectURL(url), 30_000);
      },
      error: (err) => {
        this.exporting.set(null);
        this.error.set(apiErrorMessage(err));
      },
    });
  }

  sort(col: ReportColumn): void {
    if (this.sortKey() === col.key) this.sortDesc.set(!this.sortDesc());
    else {
      this.sortKey.set(col.key);
      this.sortDesc.set(kindOf(col.kind) !== 'Text');
    }
  }

  isNumeric(col: ReportColumn): boolean {
    const k = kindOf(col.kind);
    return k !== 'Text' && k !== 'Date';
  }

  format(col: ReportColumn, v: unknown): string {
    if (v === null || v === undefined || v === '') return this.isNumeric(col) ? '–' : '';
    if (typeof v !== 'number') return String(v);
    switch (kindOf(col.kind)) {
      case 'Money':
        return `${EUR.format(v)} €`;
      case 'Percent':
        return `${PCT.format(v)} %`;
      case 'Integer':
        return INT.format(v);
      default:
        return DEC.format(v);
    }
  }

  private params() {
    const mode = this.period();
    return {
      from: mode === 'Range' ? this.from : null,
      to: mode === 'None' ? null : this.to,
      groupBy: this.groupBy,
    };
  }
}
