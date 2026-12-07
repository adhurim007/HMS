import { ChangeDetectionStrategy, Component, Input, computed, signal } from '@angular/core';
import { ValueFormat, formatAxis, formatValue, seriesColor, toneColor } from './chart-utils';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/**
 * Donut with a 2px surface gap between segments, total in the centre and a legend that
 * shows every slice's value and share (direct labels), so colour never carries meaning alone.
 */
@Component({
  selector: 'hms-donut-chart',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="donut">
      <svg viewBox="0 0 120 120" role="img" [attr.aria-label]="seriesName + ', total ' + totalText()">
        @if (total() === 0) {
          <circle cx="60" cy="60" r="46" fill="none" stroke="var(--viz-grid)" stroke-width="16" />
        }
        @for (s of slices(); track s.label) {
          <path [attr.d]="s.path" [attr.fill]="s.color" class="seg"
                [attr.opacity]="active() === null || active() === s.i ? 1 : 0.35"
                (pointerenter)="active.set(s.i)" (pointerleave)="active.set(null)" />
        }
        <text x="60" y="58" text-anchor="middle" class="total">{{ centre() }}</text>
        <text x="60" y="72" text-anchor="middle" class="total-label">{{ active() !== null ? slices()[active()!].label : ('ui.total' | t) }}</text>
      </svg>
      <ul class="legend list-unstyled mb-0">
        @for (s of slices(); track s.label) {
          <li tabindex="0" (pointerenter)="active.set(s.i)" (pointerleave)="active.set(null)"
              (focus)="active.set(s.i)" (blur)="active.set(null)" [class.dim]="active() !== null && active() !== s.i">
            <span class="viz-swatch" [style.background]="s.color"></span>
            <span class="name text-truncate">{{ s.label }}</span>
            <span class="val">{{ s.text }}</span>
            <span class="pct">{{ s.pct }}%</span>
          </li>
        } @empty {
          <li class="text-muted small">{{ 'ui.noDataForThisPeriod' | t }}</li>
        }
      </ul>
    </div>
  `,
  styles: [
    `
      :host { display: block; }
      .donut { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; }
      svg { width: 150px; height: 150px; flex-shrink: 0; }
      .seg { stroke: var(--viz-surface); stroke-width: 2; transition: opacity 0.15s ease; }
      .total { font-size: 14px; font-weight: 700; fill: var(--viz-text); }
      .total-label { font-size: 8px; fill: var(--viz-muted); }
      .legend { flex: 1; min-width: 160px; }
      .legend li {
        display: grid; grid-template-columns: 12px 1fr auto 40px; align-items: center; gap: 8px;
        font-size: 13px; padding: 3px 4px; border-radius: 4px; outline: none; transition: opacity 0.15s ease;
      }
      .legend li:focus-visible { background: var(--viz-grid); }
      .legend li.dim { opacity: 0.45; }
      .val { font-weight: 600; color: var(--viz-text); }
      .pct { color: var(--viz-muted); text-align: right; font-size: 12px; }
    `,
  ],
})
export class DonutChartComponent {
  @Input() set labels(v: string[]) {
    this.labelsSig.set(v ?? []);
  }
  @Input() set data(v: number[]) {
    this.valuesSig.set(v ?? []);
  }
  @Input() set tones(v: string[] | null | undefined) {
    this.tonesSig.set(v ?? null);
  }
  @Input() seriesName = '';
  @Input() format: ValueFormat | string = 'number';

  private readonly labelsSig = signal<string[]>([]);
  private readonly valuesSig = signal<number[]>([]);
  private readonly tonesSig = signal<string[] | null>(null);
  readonly active = signal<number | null>(null);

  readonly total = computed(() => this.valuesSig().reduce((a, b) => a + Math.max(0, b), 0));
  readonly totalText = computed(() => formatValue(this.total(), this.format));

  /** Centre label: the hovered slice or the total, compacted so it fits inside the ring. */
  readonly centre = computed(() => {
    const i = this.active();
    const value = i === null ? this.total() : Math.max(0, this.valuesSig()[i] ?? 0);
    const full = formatValue(value, this.format);
    return full.length > 8 ? formatAxis(value, this.format) : full;
  });

  readonly slices = computed(() => {
    const vals = this.valuesSig();
    const total = this.total();
    const tones = this.tonesSig();
    let angle = -Math.PI / 2;
    return this.labelsSig().map((label, i) => {
      const v = Math.max(0, vals[i] ?? 0);
      const sweep = total === 0 ? 0 : (v / total) * Math.PI * 2;
      const path = arc(60, 60, 54, 38, angle, angle + sweep);
      angle += sweep;
      return {
        i,
        label,
        path,
        color: tones?.[i] ? toneColor(tones[i]) : seriesColor(i),
        text: formatValue(v, this.format),
        pct: total === 0 ? 0 : Math.round((v / total) * 100),
      };
    });
  });
}

function arc(cx: number, cy: number, r: number, r0: number, a0: number, a1: number): string {
  if (a1 - a0 <= 0.0001) return '';
  if (a1 - a0 >= Math.PI * 2 - 0.0001) a1 = a0 + Math.PI * 2 - 0.0001;
  const large = a1 - a0 > Math.PI ? 1 : 0;
  const p = (rad: number, a: number) => `${(cx + rad * Math.cos(a)).toFixed(2)},${(cy + rad * Math.sin(a)).toFixed(2)}`;
  return `M${p(r, a0)} A${r},${r} 0 ${large} 1 ${p(r, a1)} L${p(r0, a1)} A${r0},${r0} 0 ${large} 0 ${p(r0, a0)} Z`;
}
