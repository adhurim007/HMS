import { ChangeDetectionStrategy, Component, DestroyRef, Input, OnChanges, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { DuplicateProbe, PatientDuplicatesService, PossibleDuplicate } from './patient-duplicates.api';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';

/** Yellow box under the registration form listing existing patients that match what is being typed. */
@Component({
  selector: 'app-possible-duplicates',
  imports: [CommonModule, RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (matches().length > 0) {
      <div class="alert alert-warning py-2 mb-3" role="alert">
        <div class="fw-semibold mb-1"><i class="ri-user-search-line me-1"></i>{{ 'dup.possibleTitle' | t }}</div>
        <ul class="mb-1 ps-3 small">
          @for (m of matches(); track m.patient.id) {
            <li>
              <a [routerLink]="['/patients', m.patient.id, 'card']" target="_blank" class="fw-semibold">{{ m.patient.fullName }}</a>
              <span class="text-muted"> · {{ m.patient.medicalRecordNumber }}</span>
              @if (m.patient.dateOfBirth) { <span class="text-muted"> · {{ m.patient.dateOfBirth | date: 'dd.MM.yyyy' }}</span> }
              @if (m.patient.phone) { <span class="text-muted"> · {{ m.patient.phone }}</span> }
              <span class="text-muted"> — {{ ('dup.reason.' + m.reason) | t }}</span>
            </li>
          }
        </ul>
        <div class="small">{{ 'dup.possibleHint' | t }}</div>
      </div>
    }
  `,
})
export class PossibleDuplicatesComponent implements OnChanges {
  private readonly api = inject(PatientDuplicatesService);
  private readonly probes = new Subject<DuplicateProbe>();

  @Input() fullName: string | null | undefined;
  @Input() dateOfBirth: string | null | undefined;
  @Input() phone: string | null | undefined;
  @Input() email: string | null | undefined;
  /** The record being edited, so it does not match itself. */
  @Input() excludeId: number | null | undefined;

  readonly matches = signal<PossibleDuplicate[]>([]);

  constructor() {
    this.probes
      .pipe(
        debounceTime(500),
        distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
        switchMap((p) => (this.worthChecking(p) ? this.api.check(p).pipe(catchError(() => of([]))) : of([]))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((list) => this.matches.set(list));
  }

  ngOnChanges(): void {
    this.probes.next({ fullName: this.fullName, dateOfBirth: this.dateOfBirth, phone: this.phone, email: this.email, excludeId: this.excludeId });
  }

  /** A first name alone or a few phone digits would match half the register. */
  private worthChecking(p: DuplicateProbe): boolean {
    const words = (p.fullName ?? '').trim().split(/\s+/).filter((w) => w.length > 1);
    const digits = (p.phone ?? '').replace(/\D/g, '');
    return words.length >= 2 || digits.length >= 8 || (p.email ?? '').includes('@');
  }
}
