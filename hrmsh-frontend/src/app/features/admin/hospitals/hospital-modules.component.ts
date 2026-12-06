import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../../environments/environment';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DrawerComponent, FeedbackService } from '../../../shared/ui';
import { HospitalDto } from './hospitals.api';

interface ModuleRow { module: string; active: boolean; }

/** Switches the optional modules of one hospital on or off. */
@Component({
  selector: 'app-hospital-modules',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, TranslatePipe, DrawerComponent],
  template: `
<hms-drawer [open]="!!hospital()" [title]="'hospModules.title' | t" [subtitle]="hospital()?.name ?? null" (closed)="closed.emit()">
  <p class="text-muted small">{{ 'hospModules.hint' | t }}</p>
  @for (r of rows(); track r.module) {
    <div class="form-check form-switch mb-2">
      <input class="form-check-input" type="checkbox" role="switch" [id]="'hm-' + r.module" [(ngModel)]="r.active" />
      <label class="form-check-label" [for]="'hm-' + r.module">{{ ('perm.module.' + r.module) | t }}</label>
    </div>
  }
  <ng-container drawer-footer>
    <button type="button" class="btn btn-light" (click)="closed.emit()">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy() || rows().length === 0" (click)="save()">{{ 'common.save' | t }}</button>
  </ng-container>
</hms-drawer>
  `,
})
export class HospitalModulesComponent {
  readonly hospital = input<HospitalDto | null>(null);
  readonly closed = output<void>();

  private readonly http = inject(HttpClient);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  readonly rows = signal<ModuleRow[]>([]);
  readonly busy = signal(false);

  constructor() {
    effect((onCleanup) => {
      const h = this.hospital();
      this.rows.set([]);
      if (!h) return;
      const sub = this.http.get<{ data: ModuleRow[] }>(`${environment.apiUrl}/Hospitals/${h.id}/modules`).subscribe({
        next: (r) => this.rows.set(r.data),
        error: (e) => this.feedback.error(apiErrorMessage(e)),
      });
      onCleanup(() => sub.unsubscribe());
    }, { allowSignalWrites: true });
  }

  save(): void {
    const h = this.hospital();
    if (!h) return;
    this.busy.set(true);
    this.http.put(`${environment.apiUrl}/Hospitals/${h.id}/modules`, { activeModules: this.rows().filter((r) => r.active).map((r) => r.module) }).subscribe({
      next: () => { this.busy.set(false); this.feedback.success(this.i18n.t('hospModules.saved')); this.closed.emit(); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e)); },
    });
  }
}
