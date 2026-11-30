import { ChangeDetectionStrategy, Component, Input, computed, signal } from '@angular/core';
import { ResizeHost } from './resize-host';
import { ValueFormat, barPath, formatAxis, formatValue, niceMax, seriesColor, toneColor } from './chart-utils';

/**
 * Vertical bar chart for one series. Bars are thin with a 4px rounded data end anchored to the
 * zero baseline (negative values grow downward), a gap between bars, per-bar hover/focus tooltip.
 * Optional per-category tones colour bars by status (e.g. invoice age).
 */
@Component({
  selector: 'hms-bar-chart',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="wrap" [style.height.px]="height">
      <svg [attr.width]="width()" [attr.height]="height" role="img" [attr.aria-label]="seriesName">
        @for (g of geo().grid; track g.y) {
          <line [attr.x1]="pad.l" [attr.x2]="width() - pad.r" [attr.y1]="g.y" [attr.y2]="g.y" class="grid" />
          <text [attr.x]="pad.l - 6" [attr.y]="g.y + 4" text-anchor="end" class="axis">{{ g.label }}</text>
        }
        <line [attr.x1]="pad.l" [attr.x2]="width() - pad.r" [attr.y1]="geo().zero" [attr.y2]="geo().zero" class="baseline" />
        @for (b of geo().bars; track b.i) {
          <g class="bar" tabindex="0" role="img"
             [attr.aria-label]="labels[b.i] + ': ' + fmt(values[b.i])"
             (pointerenter)="active.set(b.i)" (pointerleave)="active.set(null)"
             (focus)="active.set(b.i)" (blur)="active.set(null)">
            <!-- hit target larger than the mark -->
            <rect [attr.x]="b.slotX" [attr.y]="pad.t" [attr.width]="b.slotW" [attr.height]="plotH()" fill="transparent" />
            <path [attr.d]="b.path" [attr.fill]="b.color" [attr.opacity]="active() === null || active() === b.i ? 1 : 0.45" />
          </g>
          @if (b.showLabel) {
            <text [attr.x]="b.cx" [attr.y]="height - 6" text-anchor="middle" class="axis">{{ labels[b.i] }}</text>
          }
        }
      </svg>
      @if (active() !== null && geo().bars[active()!]; as b) {
        <div class="viz-tooltip" [style.left.px]="b.cx" [style.top.px]="b.top">
          <strong>{{ fmt(values[b.i]) }}</strong>
          <span class="viz-tooltip-label">{{ labels[b.i] }}</span>
        </div>
      }
    </div>
  `,
  styles: [
    `
      :host { display: block; width: 100%; }
      .wrap { position: relative; }
      svg { display: block; overflow: visible; }
      .grid { stroke: var(--viz-grid); stroke-width: 1; }
      .baseline { stroke: var(--viz-axis); stroke-width: 1; }
      .axis { fill: var(--viz-muted); font-size: 11px; }
      .bar { outline: none; cursor: default; }
      .bar:focus-visible path { stroke: var(--viz-text); stroke-width: 1.5; }
      path { transition: opacity 0.15s ease; }
    `,
  ],
})
export class BarChartComponent extends ResizeHost {
  @Input() labels: string[] = [];
  @Input() set data(v: number[]) {
    this.values = v ?? [];
    this.valuesSig.set(this.values);
  }
  @Input() tones: string[] | null = null;
  @Input() seriesName = '';
  @Input() format: ValueFormat | string = 'number';
  @Input() height = 220;

  values: number[] = [];
  private readonly valuesSig = signal<number[]>([]);
  readonly active = signal<number | null>(null);
  readonly pad = { l: 52, r: 8, t: 12, b: 24 };

  readonly plotH = computed(() => Math.max(10, this.height - this.pad.t - this.pad.b));

  readonly geo = computed(() => {
    const vals = this.valuesSig();
    const w = Math.max(10, this.width() - this.pad.l - this.pad.r);
    const h = this.plotH();
    const hasNeg = vals.some((v) => v < 0);
    const maxPos = niceMax(Math.max(0, ...vals));
    const maxNeg = hasNeg ? niceMax(Math.max(0, ...vals.map((v) => -v))) : 0;
    const range = maxPos + maxNeg;
    const zero = this.pad.t + (maxPos / range) * h;
    const n = Math.max(1, vals.length);
    const slotW = w / n;
    const barW = Math.max(3, Math.min(28, slotW - 2)); // ≥2px gap between bars
    const every = Math.max(1, Math.ceil(n / Math.max(2, Math.floor(w / 56))));

    const bars = vals.map((v, i) => {
      const len = (Math.abs(v) / range) * h;
      const x = this.pad.l + i * slotW + (slotW - barW) / 2;
      const y = v >= 0 ? zero - len : zero;
      return {
        i,
        cx: x + barW / 2,
        top: v >= 0 ? zero - len : zero,
        slotX: this.pad.l + i * slotW,
        slotW,
        path: barPath(x, y, barW, len, v < 0),
        color: this.tones?.[i] ? toneColor(this.tones[i]) : seriesColor(0),
        showLabel: i % every === 0 || (i === n - 1 && (n - 1) % every >= every * 0.6),
      };
    });

    const grid = [0, 0.5, 1].map((f) => ({ y: zero - f * (maxPos / range) * h, label: formatAxis(maxPos * f, this.format) }));
    if (hasNeg) grid.push({ y: zero + (maxNeg / range) * h, label: formatAxis(-maxNeg, this.format) });
    return { bars, grid, zero };
  });

  fmt(v: number): string {
    return formatValue(v, this.format);
  }
}
