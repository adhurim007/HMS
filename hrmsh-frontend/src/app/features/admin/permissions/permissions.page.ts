import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ApiService } from '../../../core/services/api.service';
import { PermissionsService } from '../../../core/services/permissions.service';
import { FeedbackService } from '../../../shared/ui';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

type DefaultAccess = 'None' | 'Partial' | 'Full' | 0 | 1 | 2;

interface Cell {
  role: string;
  default: DefaultAccess;
  override: boolean | null;
  effective: boolean;
  locked: boolean;
}

interface ActionRow {
  action: string;
  key: string;
  endpoints: number;
  cells: Cell[];
}

interface ModuleRow {
  module: string;
  actions: ActionRow[];
}

interface Matrix {
  roles: string[];
  modules: ModuleRow[];
  overrideCount: number;
}

/**
 * Role × module × action. Each cell starts from the access written in the code (the default);
 * a click cycles default → allowed → denied → default. Changes apply at once to the API and the pages.
 */
@Component({
  selector: 'app-permissions-page',
  imports: [CommonModule, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .perm-table th, .perm-table td { text-align: center; vertical-align: middle; }
    .perm-table th:first-child, .perm-table td:first-child { text-align: left; }
    .perm-module td { background: var(--vz-tertiary-bg); font-weight: 600; text-align: left !important; }
    .perm-cell { width: 34px; height: 30px; border-radius: 6px; border: 1px solid var(--vz-border-color); background: var(--vz-body-bg);
      display: inline-flex; align-items: center; justify-content: center; font-size: 16px; line-height: 1; }
    .perm-cell:hover:not(:disabled) { border-color: var(--vz-primary); }
    .perm-cell.ov-allow { background: var(--vz-success-bg-subtle); border: 2px solid var(--vz-success); }
    .perm-cell.ov-deny { background: var(--vz-danger-bg-subtle); border: 2px solid var(--vz-danger); }
    .perm-cell:disabled { opacity: .6; cursor: not-allowed; }
    .legend .perm-cell { width: 26px; height: 22px; font-size: 13px; vertical-align: middle; margin-right: 4px; }
  `],
  template: `
    <div class="page-title-box d-sm-flex align-items-center justify-content-between">
      <h4 class="mb-sm-0">{{ 'perm.title' | t }}</h4>
      <button type="button" class="btn btn-sm btn-outline-danger" (click)="reset()" [disabled]="!data() || data()!.overrideCount === 0 || busy()">
        <i class="ri-restart-line me-1"></i>{{ 'perm.reset' | t }}
      </button>
    </div>

    <div class="alert alert-info small py-2"><i class="ri-information-line me-1"></i>{{ 'perm.intro' | t }}</div>

    <div class="legend d-flex flex-wrap gap-3 small text-muted mb-2">
      <span><span class="perm-cell"><i class="ri-check-line text-success"></i></span>{{ 'perm.legend.full' | t }}</span>
      <span><span class="perm-cell"><i class="ri-contrast-2-line text-warning"></i></span>{{ 'perm.legend.partial' | t }}</span>
      <span><span class="perm-cell"><i class="ri-subtract-line text-muted"></i></span>{{ 'perm.legend.none' | t }}</span>
      <span><span class="perm-cell ov-allow"><i class="ri-check-line text-success"></i></span>{{ 'perm.legend.allowed' | t }}</span>
      <span><span class="perm-cell ov-deny"><i class="ri-close-line text-danger"></i></span>{{ 'perm.legend.denied' | t }}</span>
      <span><span class="perm-cell"><i class="ri-lock-line"></i></span>{{ 'perm.legend.locked' | t }}</span>
    </div>

    @if (data(); as m) {
      <div class="card">
        <div class="table-responsive">
          <table class="table table-sm table-bordered perm-table mb-0">
            <thead class="table-light">
              <tr>
                <th style="min-width: 200px">{{ 'perm.moduleAction' | t }}</th>
                @for (r of m.roles; track r) { <th>{{ ('perm.role.' + r) | t }}</th> }
              </tr>
            </thead>
            <tbody>
              @for (mod of m.modules; track mod.module) {
                <tr class="perm-module"><td [attr.colspan]="m.roles.length + 1">{{ ('perm.module.' + mod.module) | t }}</td></tr>
                @for (a of mod.actions; track a.key) {
                  <tr>
                    <td class="ps-3">
                      {{ ('perm.action.' + a.action) | t }}
                      <span class="small text-muted ms-1" [title]="'perm.endpointsHint' | t">({{ a.endpoints }})</span>
                    </td>
                    @for (c of a.cells; track c.role) {
                      <td>
                        <button type="button" class="perm-cell" [class.ov-allow]="c.override === true" [class.ov-deny]="c.override === false"
                                [disabled]="c.locked || busy()" (click)="cycle(a, c)" [title]="tooltip(a, c)"
                                [attr.aria-label]="tooltip(a, c)">
                          @if (c.locked) { <i class="ri-lock-line"></i> }
                          @else if (c.override === true) { <i class="ri-check-line text-success"></i> }
                          @else if (c.override === false) { <i class="ri-close-line text-danger"></i> }
                          @else if (isFull(c.default)) { <i class="ri-check-line text-success"></i> }
                          @else if (isPartial(c.default)) { <i class="ri-contrast-2-line text-warning"></i> }
                          @else { <i class="ri-subtract-line text-muted"></i> }
                        </button>
                      </td>
                    }
                  </tr>
                }
              }
            </tbody>
          </table>
        </div>
      </div>
      <div class="small text-muted mt-2">{{ 'perm.changes' | t: { count: m.overrideCount } }}</div>
    } @else {
      <div class="text-center py-5"><div class="spinner-border text-primary"></div></div>
    }
  `,
})
export class PermissionsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly perms = inject(PermissionsService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  readonly data = signal<Matrix | null>(null);
  readonly busy = signal(false);

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.api.get<{ data: Matrix }>('permissions/matrix').subscribe({
      next: (r) => this.data.set(r.data),
      error: (e) => this.feedback.error(apiErrorMessage(e)),
    });
  }

  isFull(d: DefaultAccess): boolean {
    return d === 'Full' || d === 2;
  }

  isPartial(d: DefaultAccess): boolean {
    return d === 'Partial' || d === 1;
  }

  /** default → allowed → denied → default; a step that would not change the result is skipped. */
  cycle(a: ActionRow, c: Cell): void {
    let next: boolean | null;
    if (c.override === null) next = this.isFull(c.default) ? false : true;
    else if (c.override === true) next = false;
    else next = null;
    this.busy.set(true);
    this.api.put<{ data: Cell }>('permissions/matrix', { role: c.role, permission: a.key, granted: next }).subscribe({
      next: () => {
        this.busy.set(false);
        this.perms.refresh();
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  async reset(): Promise<void> {
    const ok = await this.feedback.confirm({
      title: this.i18n.t('perm.resetTitle'),
      message: this.i18n.t('perm.resetMessage'),
      confirmText: this.i18n.t('perm.reset'),
      danger: true,
    });
    if (!ok) return;
    this.busy.set(true);
    this.api.post<{ data: number }>('permissions/matrix/reset', {}).subscribe({
      next: () => {
        this.busy.set(false);
        this.perms.refresh();
        this.feedback.success(this.i18n.t('perm.resetDone'));
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  tooltip(a: ActionRow, c: Cell): string {
    const role = this.i18n.t('perm.role.' + c.role);
    if (c.locked) return this.i18n.t('perm.tip.locked');
    const def = this.isFull(c.default) ? this.i18n.t('perm.legend.full') : this.isPartial(c.default) ? this.i18n.t('perm.legend.partial') : this.i18n.t('perm.legend.none');
    const now = c.override === true ? this.i18n.t('perm.legend.allowed') : c.override === false ? this.i18n.t('perm.legend.denied') : def;
    return `${role} · ${this.i18n.t('perm.action.' + a.action)}: ${now}. ${this.i18n.t('perm.tip.click')}`;
  }
}
