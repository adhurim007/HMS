import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

export interface Crumb {
  label: string;
  link?: string;
}

/**
 * Page title row: breadcrumb, title (+ optional count), subtitle, and the page's main actions on the right.
 *
 * <hms-page-header title="Pacientët" [count]="total" [breadcrumb]="[{ label: 'Paneli', link: '/dashboard' }]">
 *   <button class="btn btn-primary">Pacient i ri</button>
 * </hms-page-header>
 */
@Component({
  selector: 'hms-page-header',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="hms-page-header">
      <div class="hms-page-header-text">
        @if (breadcrumb().length) {
          <nav class="hms-breadcrumb" aria-label="Breadcrumb">
            @for (c of breadcrumb(); track $index) {
              @if (c.link) {
                <a [routerLink]="c.link">{{ c.label }}</a>
              } @else {
                <span>{{ c.label }}</span>
              }
              <span class="hms-breadcrumb-sep" aria-hidden="true">/</span>
            }
            <span aria-current="page">{{ title() }}</span>
          </nav>
        }
        <h1 class="hms-page-title">
          {{ title() }}
          @if (count() !== null) {
            <span class="hms-page-count">{{ count() }}</span>
          }
        </h1>
        @if (subtitle()) {
          <p class="hms-page-subtitle">{{ subtitle() }}</p>
        }
      </div>
      <div class="hms-page-actions">
        <ng-content />
      </div>
    </div>
  `,
})
export class PageHeaderComponent {
  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly count = input<number | string | null>(null);
  readonly breadcrumb = input<Crumb[]>([]);
}
