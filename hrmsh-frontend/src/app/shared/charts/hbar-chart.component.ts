import { ChangeDetectionStrategy, Component, Input, computed, signal } from '@angular/core';
import { ValueFormat, formatValue } from './chart-utils';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/**
 * Horizontal ranking bars (top-N lists). Every bar carries its value as a direct label,
 * so identity and magnitude never depend on colour alone.
 */
@Component({
  selector: 'hms-hbar-chart',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="list-unstyled mb-0" role="list" [attr.aria-label]="seriesName">
      @for (r of rows(); track r.label) {
        <li class="row-item" tabindex="0" [attr.aria-label]="r.label + ': ' + r.text">
          <span class="lbl text-truncate" [title]="r.label">{{ r.label }}</span>
          <span class="track"><span class="fill" [style.width.%]="r.pct"></span></span>
          <span class="val">{{ r.text }}</span>
        </li>
      } @empty {
        <li class="text-muted small py-3 text-center">{{ 'ui.noDataForThisPeriod' | t }}</li>
      }
    </ul>
  `,
  styles: [
    `
      :host { display: block; }
      .row-item {
        display: grid; grid-template-columns: minmax(110px, 46%) 1fr auto; align-items: center;
        gap: 10px; padding: 5px 2px; border-radius: 4px; outline: none;
      }
      .row-item:hover, .row-item:focus-visible { background: var(--viz-grid); }
      .lbl { font-size: 13px; color: var(--viz-text); }
      .track { height: 10px; position: relative; }
      .fill {
        position: absolute; left: 0; top: 0; bottom: 0; min-width: 3px;
        background: var(--viz-1); border-radius: 0 4px 4px 0; transition: width 0.3s ease;
      }
      .val { font-size: 12px; font-weight: 600; color: var(--viz-text); min-width: 48px; text-align: right; }
    `,
  ],
})
export class HBarChartComponent {
  @Input() set labels(v: string[]) {
    this.labelsSig.set(v ?? []);
  }
  @Input() set data(v: number[]) {
    this.valuesSig.set(v ?? []);
  }
  @Input() seriesName = '';
  @Input() format: ValueFormat | string = 'number';

  private readonly labelsSig = signal<string[]>([]);
  private readonly valuesSig = signal<number[]>([]);

  readonly rows = computed(() => {
    const vals = this.valuesSig();
    const max = Math.max(1, ...vals);
    return this.labelsSig().map((label, i) => ({
      label,
      pct: Math.max(1, ((vals[i] ?? 0) / max) * 100),
      text: formatValue(vals[i] ?? 0, this.format),
    }));
  });
}
