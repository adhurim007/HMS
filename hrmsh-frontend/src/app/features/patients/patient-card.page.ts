import { AvatarComponent, StatusBadgeComponent, type Tone, toneForStatus } from '../../shared/ui';
import { tr } from '../../core/i18n/i18n.service';
import { PatientPortalFamilyComponent } from './patient-portal-family.component';
import { PatientPhotoComponent } from './patient-photo.component';
import { PatientTimelineComponent } from './patient-timeline.component';
import { PatientPortalAccessComponent } from './patient-portal-access.component';
import { PatientDocumentsComponent } from './patient-documents.component';
import { PatientAllergiesComponent } from '../allergies/patient-allergies.component';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { PatientVitalsComponent } from './patient-vitals.component';
import { PatientSummaryComponent } from './patient-summary.component';
import { PatientInsuranceComponent } from '../insurance/patient-insurance.component';
import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { PatientsService } from './patients.service';
import { PatientDto } from './patients.api';
import { VisitsService } from '../visits/visits.service';
import { VisitListDto } from '../visits/visits.api';
import { AppointmentsService } from '../appointments/appointments.service';
import { AppointmentDto, statusName } from '../appointments/appointments.api';
import { BillingService } from '../billing/billing.service';
import { InvoiceListDto, invoiceStatusKey, invoiceTone } from '../billing/billing.api';
import { VisitPrescriptionService } from '../visits/visit-prescription.service';
import { PrescriptionListItemDto } from '../visits/visit-prescription.api';
import { AuthService } from '../../core/services/auth.service';

@Component({
    selector: 'app-patient-card-page',
    imports: [CommonModule, RouterLink, PatientSummaryComponent, PatientTimelineComponent, PatientVitalsComponent, PatientInsuranceComponent, PatientPortalAccessComponent, PatientDocumentsComponent, PatientAllergiesComponent, PatientPhotoComponent, PatientPortalFamilyComponent, TranslatePipe, AvatarComponent, StatusBadgeComponent],
    templateUrl: './patient-card.page.html',
    styleUrl: './patient-card.page.scss'
})
export class PatientCardPage implements OnInit {
  patientId!: number;
  patient: PatientDto | null = null;

  visits: VisitListDto[] = [];
  visitsLoading = false;

  appointments: AppointmentDto[] = [];
  appointmentsLoading = false;

  invoices: InvoiceListDto[] = [];
  invoicesLoading = false;

  prescriptions: PrescriptionListItemDto[] = [];
  prescriptionsLoading = false;

  // UI state
  activeTab: 'summary' | 'timeline' | 'vitals' | 'visits' | 'appointments' | 'prescriptions' | 'invoices' | 'documents' =
    'summary';

  error = '';

  /** Reception and administrators hand out portal codes (matches the API roles). */
  get canManagePortal(): boolean {
    return ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception'].some((r) => this.auth.hasRole(r));
  }

  constructor(
    private readonly route: ActivatedRoute,
    private readonly patientsService: PatientsService,
    private readonly visitsService: VisitsService,
    private readonly appointmentsService: AppointmentsService,
    private readonly billingService: BillingService,
    private readonly prescriptionsService: VisitPrescriptionService,
    private readonly auth: AuthService,
  ) {}

  /** Parts of the record the user's role may read (as the API). */
  sees = { visits: false, appointments: false, prescriptions: false, invoices: false, documents: false };

  ngOnInit(): void {
    const a = this.auth;
    this.sees = {
      visits: a.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse', 'Laboratory'),
      appointments: a.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse'),
      prescriptions: a.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse', 'Pharmacist'),
      invoices: a.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Finance'),
      documents: a.hasAnyRole('HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse'),
    };
    const tabParam = this.route.snapshot.queryParamMap.get('tab');
    if (tabParam === 'vitals' || tabParam === 'timeline' || tabParam === 'summary') {
      this.activeTab = tabParam;
    }
    const idParam = this.route.snapshot.paramMap.get('id');
    if (!idParam) {
      this.error = tr('ui.patientIdIsMissing');
      return;
    }
    this.patientId = Number(idParam);
    if (!this.patientId || Number.isNaN(this.patientId)) {
      this.error = tr('ui.invalidPatientId');
      return;
    }

    this.loadPatient();
    if (this.sees.visits) this.loadVisits();
    if (this.sees.appointments) this.loadAppointments();
    if (this.sees.invoices) this.loadInvoices();
    if (this.sees.prescriptions) this.loadPrescriptions();
  }

  apptStatus(a: AppointmentDto): string { return statusName(a.status); }
  apptTone(a: AppointmentDto): Tone { return this.apptStatus(a) === 'Confirmed' ? 'primary' : toneForStatus(this.apptStatus(a)); }

  readonly invTone = invoiceTone;
  readonly invKey = invoiceStatusKey;

  private loadPatient(): void {
    this.patientsService.getPatient(this.patientId).subscribe({
      next: (p) => (this.patient = p),
      error: () => {
        this.patient = null;
        this.error = tr('ui.failedToLoadPatient');
      },
    });
  }

  private loadVisits(): void {
    this.visitsLoading = true;
    this.visitsService
      .getVisits({
        patientId: this.patientId,
        doctorId: null,
        from: null,
        to: null,
        page: 1,
        pageSize: 20,
        sortBy: 'VisitDate',
        sortDescending: true,
      })
      .subscribe({
        next: (res) => {
          this.visitsLoading = false;
          this.visits = res.items ?? [];
        },
        error: () => {
          this.visitsLoading = false;
          this.visits = [];
        },
      });
  }

  private loadAppointments(): void {
    this.appointmentsLoading = true;
    this.appointmentsService
      .getAppointments({
        pageNumber: 1,
        pageSize: 20,
        sortBy: 'scheduledStart',
        sortDesc: true,
        search: null,
        patientId: this.patientId,
        doctorId: null,
        departmentId: null,
        from: null,
        to: null,
        status: null,
      })
      .subscribe({
        next: (res) => {
          this.appointmentsLoading = false;
          this.appointments = res.items ?? [];
        },
        error: () => {
          this.appointmentsLoading = false;
          this.appointments = [];
        },
      });
  }

  private loadInvoices(): void {
    this.invoicesLoading = true;
    this.billingService
      .getInvoices({
        patientId: this.patientId,
        status: null,
        from: null,
        to: null,
        page: 1,
        pageSize: 20,
        sortBy: 'InvoiceDate',
        sortDescending: true,
      })
      .subscribe({
        next: (res) => {
          this.invoicesLoading = false;
          this.invoices = res.items ?? [];
        },
        error: () => {
          this.invoicesLoading = false;
          this.invoices = [];
        },
      });
  }

  private loadPrescriptions(): void {
    this.prescriptionsLoading = true;
    this.prescriptionsService
      .getList({
        page: 1,
        pageSize: 20,
        patientId: this.patientId,
        doctorId: null,
        status: null,
        from: null,
        to: null,
        search: null,
      })
      .subscribe({
        next: (res) => {
          this.prescriptionsLoading = false;
          this.prescriptions = res.items ?? [];
        },
        error: () => {
          this.prescriptionsLoading = false;
          this.prescriptions = [];
        },
      });
  }

  setTab(tab: 'summary' | 'timeline' | 'vitals' | 'visits' | 'appointments' | 'prescriptions' | 'invoices' | 'documents'): void {
    this.activeTab = tab;
  }

  get canCreateVisit(): boolean {
    // Only pure Doctor (without Reception role) can create visits.
    return this.auth.hasRole('Doctor') && !this.auth.hasRole('Reception');
  }

  get canCreateAppointment(): boolean {
    // Only pure Reception (without Doctor role) can create appointments.
    return this.auth.hasRole('Reception') && !this.auth.hasRole('Doctor');
  }
}

