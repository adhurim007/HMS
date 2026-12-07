import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, debounceTime } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { apiErrorMessage } from '../../core/utils/api-error';
import { PatientPickerComponent } from '../../shared/patient-picker.component';
import { AvatarComponent, DrawerComponent, EmptyStateComponent, FeedbackService, PageHeaderComponent, StatusBadgeComponent } from '../../shared/ui';
import { DoctorsService } from '../doctors/doctors.service';
import { DoctorDto } from '../doctors/doctors.api';
import { PatientDto } from '../patients/patients.api';
import { PatientsService } from '../patients/patients.service';
import { VisitListDto, VisitStatus } from './visits.api';
import { VisitsService } from './visits.service';

/** All visits with search and filters; a visit opens on its own screen (/visits/:id). */
@Component({
  selector: 'app-visits-page',
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe, PatientPickerComponent, DrawerComponent, PageHeaderComponent, AvatarComponent, EmptyStateComponent, StatusBadgeComponent],
  templateUrl: './visits.page.html',
  styleUrl: './visits.page.scss',
})
export class VisitsPage implements OnInit {
  private readonly api = inject(VisitsService);
  private readonly patients = inject(PatientsService);
  private readonly doctorsApi = inject(DoctorsService);
  private readonly auth = inject(AuthService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly Status = VisitStatus;
  readonly statusChips: { key: string; value: VisitStatus | null }[] = [
    { key: 'common.all', value: null },
    { key: 'visit.status.open', value: VisitStatus.Open },
    { key: 'visit.status.completed', value: VisitStatus.Completed },
  ];
  visits: VisitListDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = 20;
  sortBy = 'VisitDate';
  sortDescending = true;
  loading = false;
  error = '';

  search = '';
  status: VisitStatus | null = null;
  doctorId: number | null = null;
  from: string | null = null;
  to: string | null = null;
  patient: { id: number; name: string } | null = null;
  doctors: DoctorDto[] = [];
  readonly search$ = new Subject<void>();

  /** New visit: choose the patient, then straight to the visit. */
  startOpen = false;
  pickerText = '';
  picked: PatientDto | null = null;
  starting = false;

  readonly isDoctorOnly = this.auth.hasRole('Doctor') && !this.auth.hasRole('SuperAdmin');
  readonly canStart = this.isDoctorOnly;
  /** Matches the API: reception, nurses and the lab may not delete visits. */
  readonly canDelete = ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor'].some((r) => this.auth.hasRole(r));

  get lastPage(): number { return Math.max(1, Math.ceil(this.totalCount / this.pageSize)); }

  ngOnInit(): void {
    this.search$.pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reload());
    const id = Number(this.route.snapshot.queryParamMap.get('patientId'));
    if (id > 0) {
      this.patient = { id, name: '#' + id };
      this.patients.getPatient(id).subscribe({ next: (p) => (this.patient = { id, name: p.fullName }), error: () => {} });
    }
    if (!this.isDoctorOnly) {
      this.doctorsApi
        .getDoctors({ pageNumber: 1, pageSize: 200, sortBy: 'fullName', sortDesc: false, search: null, departmentId: null, isActive: true })
        .subscribe({ next: (r) => (this.doctors = r.items ?? []), error: () => {} });
    }
    this.load();
  }

  reload(): void {
    this.page = 1;
    this.load();
  }

  load(): void {
    this.loading = true;
    this.error = '';
    this.api
      .getVisits({
        patientId: this.patient?.id, doctorId: this.doctorId, from: this.from, to: this.to, search: this.search.trim() || null, status: this.status,
        page: this.page, pageSize: this.pageSize, sortBy: this.sortBy, sortDescending: this.sortDescending,
      })
      .subscribe({
        next: (r) => {
          this.loading = false;
          this.visits = r.items;
          this.totalCount = r.totalCount;
        },
        error: (e) => {
          this.loading = false;
          this.error = apiErrorMessage(e);
        },
      });
  }

  clearFilters(): void {
    this.search = '';
    this.status = null;
    this.doctorId = null;
    this.from = null;
    this.to = null;
    this.patient = null;
    this.reload();
  }

  sort(column: string): void {
    if (this.sortBy === column) this.sortDescending = !this.sortDescending;
    else {
      this.sortBy = column;
      this.sortDescending = true;
    }
    this.load();
  }

  go(delta: number): void {
    const next = this.page + delta;
    if (next < 1 || next > this.lastPage) return;
    this.page = next;
    this.load();
  }

  openStart(): void {
    if (this.patient) {
      this.start(this.patient.id);
      return;
    }
    this.pickerText = '';
    this.picked = null;
    this.startOpen = true;
  }

  start(patientId: number): void {
    if (this.starting) return;
    this.starting = true;
    this.api.start({ patientId }).subscribe({
      next: (v) => {
        this.starting = false;
        this.router.navigate(['/visits', v.id]);
      },
      error: (e) => {
        this.starting = false;
        this.feedback.error(apiErrorMessage(e));
      },
    });
  }

  open(v: VisitListDto): void {
    this.router.navigate(['/visits', v.id]);
  }

  async remove(v: VisitListDto): Promise<void> {
    const ok = await this.feedback.confirm({ title: this.i18n.t('visits.deleteTitle'), message: v.patientName ?? '', confirmText: this.i18n.t('common.delete'), danger: true });
    if (!ok) return;
    this.api.deleteVisit(v.id).subscribe({ next: () => this.load(), error: (e) => this.feedback.error(apiErrorMessage(e)) });
  }
}
