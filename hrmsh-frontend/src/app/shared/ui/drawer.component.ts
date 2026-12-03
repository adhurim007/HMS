import { ChangeDetectionStrategy, Component, HostListener, input, output } from '@angular/core';

/**
 * Side panel for create/edit forms: slides in from the right on desktop, full screen on phones.
 * The footer stays visible, so Save/Cancel are always reachable.
 *
 * <hms-drawer [open]="editing" title="Pacient i ri" subtitle="Fushat me * janë të detyrueshme" (closed)="editing = false">
 *   <form id="patient-form" (ngSubmit)="save()"> … </form>
 *   <ng-container drawer-footer>
 *     <button type="button" class="btn btn-light" (click)="editing = false">Anulo</button>
 *     <button type="submit" form="patient-form" class="btn btn-primary">Ruaj</button>
 *   </ng-container>
 * </hms-drawer>
 */
@Component({
    selector: 'hms-drawer',
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
    @if (open()) {
      <div class="hms-drawer-backdrop" (click)="closed.emit()"></div>
      <aside class="hms-drawer" [class.hms-drawer--wide]="size() === 'wide'" role="dialog" aria-modal="true" [attr.aria-label]="title()">
        <header class="hms-drawer-head">
          <div>
            <h2 class="hms-drawer-title">{{ title() }}</h2>
            @if (subtitle()) {
              <p class="hms-drawer-subtitle">{{ subtitle() }}</p>
            }
          </div>
          <button type="button" class="hms-icon-btn hms-icon-btn--sm" (click)="closed.emit()" aria-label="Mbyll">
            <i class="ri-close-line" aria-hidden="true"></i>
          </button>
        </header>
        <div class="hms-drawer-body">
          <ng-content />
        </div>
        <footer class="hms-drawer-foot">
          <ng-content select="[drawer-footer]" />
        </footer>
      </aside>
    }
  `
})
export class DrawerComponent {
  readonly open = input(false);
  readonly title = input.required<string>();
  readonly subtitle = input<string | null>(null);
  readonly size = input<'default' | 'wide'>('default');
  readonly closed = output<void>();

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.open()) this.closed.emit();
  }
}
