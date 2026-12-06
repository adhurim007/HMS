import { ChangeDetectionStrategy, Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AllergyConflict, DrugInteraction } from './allergies.api';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Boxes listing allergy conflicts and drug interactions of medicines (prescribing, dispensing, selling). */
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
        @if (overrideReason && !interactions.length) {
          <div class="small mt-2"><span class="fw-semibold">{{ 'allergy.overrideReason' | t }}:</span> {{ overrideReason }}</div>
        }
      </div>
    }
    @if (interactions.length > 0) {
      <div class="alert mb-3" [ngClass]="majorInteraction ? 'alert-danger' : 'alert-warning'" role="alert">
        <div class="fw-semibold mb-1"><i class="ri-capsule-line me-1"></i>{{ 'safety.interactionsTitle' | t }}</div>
        <ul class="mb-0 ps-3">
          @for (i of interactions; track i.productId + '-' + i.otherMedicine + '-' + i.effect) {
            <li>
              <span class="badge me-1" [ngClass]="i.severity === 'Moderate' ? 'bg-warning text-dark' : 'bg-danger'">{{ ('safety.severity.' + i.severity) | t }}</span>
              {{ i.medicine }} + {{ i.otherMedicine }}@if (i.otherIsCurrentTherapy) { <span class="small">({{ 'safety.current' | t }})</span> }: {{ i.effect }}
            </li>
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
  @Input() interactions: DrugInteraction[] = [];

  get majorInteraction(): boolean {
    return this.interactions.some((i) => i.needsReason);
  }

  get severe(): boolean {
    return this.conflicts.some((c) => c.severity === 'Severe' || c.severity === 'LifeThreatening' || c.kind !== 'CrossReactivity');
  }
}
