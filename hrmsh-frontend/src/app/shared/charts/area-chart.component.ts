import { ChangeDetectionStrategy, Component, Input, computed, signal } from '@angular/core';
import { ResizeHost } from './resize-host';
import { ValueFormat, formatAxis, formatValue, niceMax, seriesColor } from './chart-utils';

/**
 * Area chart for one series over time: 2px line, light fill, recessive grid,
 * crosshair + tooltip on hover, arrow-key navigation when focused.
 */
@Component({
  selector: 'hms-area-chart',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="wrap" [style.height.px]="height">
      <svg [attr.width]="width()" [attr.height]="height" role="img" [attr.aria-label]="ariaLabel()"
           tabindex="0" (keydown)="onKey($event)" (blur)="active.set(null)">
        @for (g of geo().grid; track g.y) {
          <line [attr.x1]="pad.l" [attr.x2]="width() - pad.r" [attr.y1]="g.y" [attr.y2]="g.y" class="grid" />
          <text [attr.x]="pad.l - 6" [attr.y]="g.y + 4" text-anchor="end" class="axis">{{ g.label }}</text>
        }
        @for (t of geo().ticks; track t.x) {
          <text [attr.x]="t.x" [attr.y]="height - 6" text-anchor="middle" class="axis">{{ t.label }}</text>
        }
        <path [attr.d]="geo().area" [attr.fill]="color" fill-opacity="0.12" />
        <path [attr.d]="geo().line" fill="none" [attr.stroke]="color" stroke-width="2" stroke-linejoin="round" stroke-linecap="round" />

        @if (active() !== null && geo().points[active()!]; as p) {
          <line [attr.x1]="p.x" [attr.x2]="p.x" [attr.y1]="pad.t" [attr.y2]="height - pad.b" class="crosshair" />
          <circle [attr.cx]="p.x" [attr.cy]="p.y" r="5" [attr.fill]="color" class="marker" />
        }
        <rect [attr.x]="pad.l" [attr.y]="pad.t" [attr.width]="plotW()" [attr.height]="plotH()" fill="transparent"
              (pointermove)="onMove($event)" (pointerleave)="active.set(null)" />
      </svg>
      @if (active() !== null && geo().points[active()!]; as p) {
        <div class="viz-tooltip" [style.left.px]="p.x" [style.top.px]="p.y">
          <strong>{{ fmt(values[active()!]) }}</strong>
          <span class="viz-tooltip-label">{{ seriesName }} · {{ labels[active()!] }}</span>
        </div>
      }
    </div>
  `,
  styles: [
    `
      :host { display: block; width: 100%; }
      .wrap { position: relative; }
      svg { display: block; outline: none; overflow: visible; }
      svg:focus-visible { outline: 2px solid var(--viz-1); outline-offset: 2px; border-radius: 4px; }
      .grid { stroke: var(--viz-grid); stroke-width: 1; }
      .axis { fill: var(--viz-muted); font-size: 11px; }
      .crosshair { stroke: var(--viz-axis); stroke-width: 1; }
      .marker { stroke: var(--viz-surface); stroke-width: 2; }
    `,
  ],
})
export class AreaChartComponent extends ResizeHost {
  @Input() labels: string[] = [];
  @Input() set data(v: number[]) {
    this.values = v ?? [];
    this.valuesSig.set(this.values);
  }
  @Input() seriesName = '';
  @Input() format: ValueFormat | string = 'number';
  @Input() height = 220;
  @Input() colorIndex = 0;

  values: number[] = [];
  private readonly valuesSig = signal<number[]>([]);
  readonly active = signal<number | null>(null);
  readonly pad = { l: 52, r: 12, t: 12, b: 24 };

  get color(): string {
    return seriesColor(this.colorIndex);
  }

  readonly plotW = computed(() => Math.max(10, this.width() - this.pad.l - this.pad.r));
  readonly plotH = computed(() => Math.max(10, this.height - this.pad.t - this.pad.b));

  readonly geo = computed(() => {
    const vals = this.valuesSig();
    const w = this.plotW();
    const h = this.plotH();
    const max = niceMax(Math.max(0, ...vals));
    const n = vals.length;
    const x = (i: number) => this.pad.l + (n <= 1 ? w / 2 : (i / (n - 1)) * w);
    const y = (v: number) => this.pad.t + h - (Math.max(0, v) / max) * h;
    const points = vals.map((v, i) => ({ x: x(i), y: y(v) }));
    const line = points.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ');
    const base = this.pad.t + h;
    const area = points.length ? `${line} L${points[points.length - 1].x},${base} L${points[0].x},${base} Z` : '';
    const grid = [0, 0.25, 0.5, 0.75, 1].map((f) => ({ y: this.pad.t + h - f * h, label: formatAxis(max * f, this.format) }));
    const every = Math.max(1, Math.ceil(n / Math.max(2, Math.floor(w / 70))));
    const ticks = this.labels
      .map((label, i) => ({ label, x: x(i), i }))
      .filter((t) => t.i % every === 0 || (t.i === n - 1 && (n - 1) % every >= every * 0.6));
    return { points, line, area, grid, ticks };
  });

  readonly ariaLabel = computed(() => {
    const vals = this.valuesSig();
    if (!vals.length) return `${this.seriesName}: no data`;
    const total = vals.reduce((a, b) => a + b, 0);
    return `${this.seriesName}, ${vals.length} points, total ${formatValue(total, this.format)}, latest ${formatValue(vals[vals.length - 1], this.format)}`;
  });

  fmt(v: number): string {
    return formatValue(v, this.format);
  }

  onMove(e: PointerEvent): void {
    const n = this.values.length;
    if (!n) return;
    const rect = (e.currentTarget as SVGRectElement).getBoundingClientRect();
    const f = (e.clientX - rect.left) / rect.width;
    this.active.set(Math.max(0, Math.min(n - 1, Math.round(f * (n - 1)))));
  }

  onKey(e: KeyboardEvent): void {
    const n = this.values.length;
    if (!n) return;
    const cur = this.active() ?? n - 1;
    if (e.key === 'ArrowLeft') this.active.set(Math.max(0, cur - 1));
    else if (e.key === 'ArrowRight') this.active.set(Math.min(n - 1, cur + 1));
    else return;
    e.preventDefault();
  }
}
