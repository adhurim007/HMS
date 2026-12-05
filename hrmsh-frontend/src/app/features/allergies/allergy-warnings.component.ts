import { ChangeDetectionStrategy, Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AllergyConflict } from './allergies.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Red box listing allergy conflicts of medicines (used while prescribing and before dispensing). */
@Component({
  selector: 'app-allergy-warnings',
  imports: [CommonModule, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (conflicts.length > 0) {
      <div class="alert mb-3" [ngClass]="severe ? 'alert-danger' : 'alert-warning'" role="alert">
        <div class="fw-semibold mb-1"><i class="ri-alarm-warning-fill me-1"></i>{{ 'allergy.conflictTitle' | t }}</div>
        <ul class="mb-0 ps-3">
          @for (c of conflicts; track c.allergyId + '-' + c.productId) {
            <li>{{ c.message }}</li>
          }
        </ul>
        @if (overrideReason) {
          <div class="small mt-2"><span class="fw-semibold">{{ 'allergy.overrideReason' | t }}:</span> {{ overrideReason }}</div>
        }
      </div>
    }
  `,
})
export class AllergyWarningsComponent {
  @Input() conflicts: AllergyConflict[] = [];
  /** Reason the prescriber gave for going ahead (shown to the pharmacy). */
  @Input() overrideReason: string | null | undefined = null;

  get severe(): boolean {
    return this.conflicts.some((c) => c.severity === 'Severe' || c.severity === 'LifeThreatening' || c.kind !== 'CrossReactivity');
  }
}
