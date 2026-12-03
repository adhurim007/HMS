import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Tone } from './status-badge.component';

/**
 * KPI card for dashboards: label, big value, a short note, and an optional chip
 * (e.g. "+12%" or "1 urgjent"). With `link` the whole card opens the related list.
 *
 * <hms-stat-card label="Terminet sot" value="14" note="9 të kryera · 5 të mbetura" chip="Sot" chipTone="primary" link="/appointments" />
 */
@Component({
  selector: 'hms-stat-card',
  imports: [RouterLink, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (link()) {
      <a class="hms-stat hms-stat--link" [routerLink]="link()">
        <ng-container *ngTemplateOutlet="body" />
      </a>
    } @else {
      <div class="hms-stat">
        <ng-container *ngTemplateOutlet="body" />
      </div>
    }
    <ng-template #body>
      <span class="hms-stat-top">
        <span class="hms-stat-label">
          @if (icon()) {<i [class]="icon()" aria-hidden="true"></i>}
          {{ label() }}
        </span>
        @if (chip()) {
          <span [class]="chipClass()">{{ chip() }}</span>
        }
      </span>
      <span class="hms-stat-value">{{ value() }}</span>
      @if (note()) {
        <span class="hms-stat-note">{{ note() }}</span>
      }
    </ng-template>
  `,
})
export class StatCardComponent {
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
  readonly note = input<string | null>(null);
  readonly chip = input<string | null>(null);
  readonly chipTone = input<Tone>('neutral');
  readonly icon = input<string | null>(null);
  readonly link = input<string | null>(null);

  protected readonly chipClass = computed(() => `hms-badge hms-badge--${this.chipTone()}`);
}
