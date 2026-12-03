import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Loading placeholder that keeps the page's shape while data arrives (instead of a lone spinner).
 *
 * <hms-skeleton [rows]="6" />            list rows with an avatar
 * <hms-skeleton variant="cards" [rows]="4" />  KPI / stat cards
 */
@Component({
    selector: 'hms-skeleton',
    changeDetection: ChangeDetectionStrategy.OnPush,
    host: { role: 'status', 'aria-live': 'polite' },
    template: `
    <span class="visually-hidden">{{ label() }}</span>
    @if (variant() === 'cards') {
      <div class="hms-skeleton-cards" aria-hidden="true">
        @for (i of items(); track i) {
          <div class="hms-skeleton-card">
            <span class="hms-skeleton-line" style="width: 40%"></span>
            <span class="hms-skeleton-line hms-skeleton-line--lg" style="width: 55%"></span>
            <span class="hms-skeleton-line" style="width: 70%"></span>
          </div>
        }
      </div>
    } @else {
      <div class="hms-skeleton-rows" aria-hidden="true">
        @for (i of items(); track i) {
          <div class="hms-skeleton-row">
            <span class="hms-skeleton-avatar"></span>
            <span class="hms-skeleton-stack">
              <span class="hms-skeleton-line" [style.width.%]="60 - (i % 3) * 10"></span>
              <span class="hms-skeleton-line hms-skeleton-line--sm" [style.width.%]="35 + (i % 2) * 10"></span>
            </span>
          </div>
        }
      </div>
    }
  `
})
export class SkeletonComponent {
  readonly rows = input(5);
  readonly variant = input<'rows' | 'cards'>('rows');
  readonly label = input('Duke u ngarkuar…');

  protected readonly items = computed(() => Array.from({ length: this.rows() }, (_, i) => i));
}
