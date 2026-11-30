import { ChangeDetectionStrategy, Component, Input, computed, signal } from '@angular/core';

/** Tiny trend line for KPI tiles (decorative: the tile states the value in text). */
@Component({
  selector: 'hms-sparkline',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg viewBox="0 0 100 28" preserveAspectRatio="none" aria-hidden="true">
      <polyline [attr.points]="points()" />
    </svg>
  `,
  styles: [
    `
      :host { display: block; }
      svg { width: 100%; height: 28px; display: block; }
      polyline { fill: none; stroke: var(--viz-1); stroke-width: 2; vector-effect: non-scaling-stroke; stroke-linejoin: round; }
    `,
  ],
})
export class SparklineComponent {
  @Input() set data(v: number[] | null | undefined) {
    this.values.set(v ?? []);
  }

  private readonly values = signal<number[]>([]);

  readonly points = computed(() => {
    const v = this.values();
    if (v.length < 2) return '';
    const min = Math.min(...v);
    const max = Math.max(...v);
    const span = max - min || 1;
    return v.map((x, i) => `${(i / (v.length - 1)) * 100},${26 - ((x - min) / span) * 24}`).join(' ');
  });
}
