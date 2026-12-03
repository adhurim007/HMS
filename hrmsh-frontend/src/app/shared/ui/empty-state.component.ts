import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Shown when a list or panel has nothing to display. Put the next useful action inside.
 *
 * <hms-empty-state icon="ri-user-search-line" title="Nuk u gjet asnjë pacient" text="Provo një kërkim tjetër.">
 *   <button class="btn btn-primary">Pacient i ri</button>
 * </hms-empty-state>
 */
@Component({
    selector: 'hms-empty-state',
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    <div class="hms-empty" [class.hms-empty--compact]="compact()">
      <span class="hms-empty-icon" aria-hidden="true"><i [class]="icon()"></i></span>
      <p class="hms-empty-title">{{ title() }}</p>
      @if (text()) {
        <p class="hms-empty-text">{{ text() }}</p>
      }
      <div class="hms-empty-actions"><ng-content /></div>
    </div>
  `
})
export class EmptyStateComponent {
  readonly title = input.required<string>();
  readonly text = input<string | null>(null);
  readonly icon = input('ri-inbox-line');
  readonly compact = input(false);
}
