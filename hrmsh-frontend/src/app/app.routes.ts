import { Routes } from '@angular/router';
import { MainLayoutComponent } from './layout/main-layout.component';
import { authGuard, patientGuard } from './core/guards/auth.guard';
import { permissionChildGuard, roleGuard } from './core/guards/role.guard';

export const routes: Routes = [
  {
    path: '',
    component: MainLayoutComponent,
    canActivateChild: [authGuard, permissionChildGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        loadComponent: () =>
          import('./features/dashboard/dashboard.page').then(
            (m) => m.DashboardPage,
          ),
      },
      {
        path: 'patients',
        loadComponent: () =>
          import('./features/patients/patients.page').then(
            (m) => m.PatientsPage,
          ),
      },
      {
        path: 'patients/duplicates',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/patients/duplicates/patient-duplicates.page').then(
            (m) => m.PatientDuplicatesPage,
          ),
      },
      {
        path: 'patients/:id/card',
        loadComponent: () =>
          import('./features/patients/patient-card.page').then(
            (m) => m.PatientCardPage,
          ),
      },
      {
        path: 'patients/:id/billing',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Finance'] },
        loadComponent: () =>
          import('./features/patients/patient-billing.page').then(
            (m) => m.PatientBillingPage,
          ),
      },
      {
        path: 'appointments/calendar',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Doctor', 'Manager'] },
        loadComponent: () =>
          import('./features/appointments/appointment-scheduler.page').then(
            (m) => m.AppointmentSchedulerPage,
          ),
      },
      {
        path: 'appointments',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse'] },
        loadComponent: () =>
          import('./features/appointments/appointments.page').then(
            (m) => m.AppointmentsPage,
          ),
      },
      {
        path: 'my-day',
        canActivate: [roleGuard],
        data: { roles: ['Doctor', 'SuperAdmin'] },
        loadComponent: () => import('./features/visits/my-day.page').then((m) => m.MyDayPage),
      },
      {
        path: 'visits',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse', 'Laboratory'] },
        loadComponent: () =>
          import('./features/visits/visits.page').then(
            (m) => m.VisitsPage,
          ),
      },
      {
        path: 'visits/templates',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse'] },
        loadComponent: () =>
          import('./features/visits/clinical-templates.page').then(
            (m) => m.ClinicalTemplatesPage,
          ),
      },
      {
        path: 'visits/:id',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse', 'Laboratory'] },
        canDeactivate: [(page: import('./features/visits/visit-workspace.page').VisitWorkspacePage) => page.canLeave()],
        loadComponent: () => import('./features/visits/visit-workspace.page').then((m) => m.VisitWorkspacePage),
      },
      {
        path: 'visits/:id/prescription',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor'] },
        loadComponent: () =>
          import('./features/visits/visit-prescription.page').then(
            (m) => m.VisitPrescriptionPage,
          ),
      },
      {
        path: 'prescriptions',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Reception', 'Pharmacist', 'Nurse'] },
        loadComponent: () =>
          import('./features/prescriptions/prescriptions.page').then(
            (m) => m.PrescriptionsPage,
          ),
      },
      {
        path: 'doctors',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Reception'] },
        loadComponent: () =>
          import('./features/doctors/doctors.page').then(
            (m) => m.DoctorsPage,
          ),
      },
      {
        path: 'pharmacy/products',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Pharmacist', 'Finance'] },
        loadComponent: () =>
          import('./features/pharmacy/products.page').then(
            (m) => m.PharmacyProductsPage,
          ),
      },
      {
        path: 'pharmacy/stock',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Pharmacist', 'Finance'] },
        loadComponent: () =>
          import('./features/pharmacy/stock.page').then(
            (m) => m.PharmacyStockPage,
          ),
      },
      {
        path: 'pharmacy/stock-by-facility',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Pharmacist', 'Manager'] },
        loadComponent: () =>
          import('./features/pharmacy/facility-stock.page').then((m) => m.FacilityStockPage),
      },
      {
        path: 'staff/roster',
        loadComponent: () => import('./features/staff/staff-roster.page').then((m) => m.StaffRosterPage),
      },
      {
        path: 'pharmacy/transfers',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Pharmacist', 'Manager'] },
        loadComponent: () => import('./features/pharmacy/transfers.page').then((m) => m.StockTransfersPage),
      },
      {
        path: 'pharmacy/write-offs',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Pharmacist', 'Manager'] },
        loadComponent: () => import('./features/pharmacy/write-offs.page').then((m) => m.StockWriteOffsPage),
      },
      {
        path: 'pharmacy/purchases',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Pharmacist', 'Manager'] },
        loadComponent: () =>
          import('./features/pharmacy/purchases.page').then(
            (m) => m.PharmacyPurchasesPage,
          ),
      },
      {
        path: 'pharmacy/orders',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Pharmacist', 'Manager'] },
        loadComponent: () =>
          import('./features/pharmacy/orders.page').then((m) => m.PurchaseOrdersPage),
      },
      {
        path: 'pharmacy/sales',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Pharmacist', 'Manager'] },
        loadComponent: () =>
          import('./features/pharmacy/sales.page').then(
            (m) => m.PharmacySalesPage,
          ),
      },
      {
        path: 'billing/expenses',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Manager'] },
        loadComponent: () => import('./features/billing/finance/expenses.page').then((m) => m.ExpensesPage),
      },
      {
        path: 'billing/daily-close',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Finance', 'Manager'] },
        loadComponent: () => import('./features/billing/finance/daily-close.page').then((m) => m.DailyClosePage),
      },
      {
        path: 'billing/fiscal',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance', 'Reception'] },
        loadComponent: () => import('./features/billing/finance/fiscal.page').then((m) => m.FiscalPage),
      },
      {
        path: 'billing/discounts',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () => import('./features/billing/finance/discount-requests.page').then((m) => m.DiscountRequestsPage),
      },
      {
        path: 'billing',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager'], view: 'invoices' },
        loadComponent: () =>
          import('./features/billing/billing.page').then(
            (m) => m.BillingPage,
          ),
      },
      {
        path: 'insurance',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance', 'Reception'] },
        loadComponent: () =>
          import('./features/insurance/insurance.page').then((m) => m.InsurancePage),
      },
      {
        path: 'inpatient/shift',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse'] },
        loadComponent: () =>
          import('./features/inpatient/shift-board.page').then((m) => m.ShiftBoardPage),
      },
      {
        path: 'inpatient/admissions/:id',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse', 'Reception'] },
        loadComponent: () =>
          import('./features/inpatient/admission.page').then((m) => m.AdmissionPage),
      },
      {
        path: 'inpatient',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse', 'Reception'] },
        loadComponent: () =>
          import('./features/inpatient/inpatient.page').then((m) => m.InpatientPage),
      },
      {
        path: 'queue',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Nurse', 'Reception', 'Laboratory'] },
        loadComponent: () =>
          import('./features/queue/queue.page').then((m) => m.QueuePage),
      },
      {
        path: 'cash-register',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager', 'Pharmacist', 'Laboratory'] },
        loadComponent: () =>
          import('./features/cash-register/cash-register.page').then(
            (m) => m.CashRegisterPage,
          ),
      },
      {
        path: 'admin/service-catalog',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance'] },
        loadComponent: () =>
          import('./features/billing/service-catalog.page').then(
            (m) => m.ServiceCatalogPage,
          ),
      },
      {
        path: 'diagnostics',
        pathMatch: 'full',
        redirectTo: 'diagnostics/laboratory-workflow',
      },
      {
        path: 'diagnostics/test-catalog',
        canActivate: [roleGuard],
        loadComponent: () =>
          import('./features/diagnostics/diagnostics.page').then(
            (m) => m.DiagnosticsPage,
          ),
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Laboratory'], view: 'tests' },
      },
      {
        path: 'diagnostics/laboratory-workflow',
        canActivate: [roleGuard],
        loadComponent: () =>
          import('./features/diagnostics/diagnostics.page').then(
            (m) => m.DiagnosticsPage,
          ),
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Laboratory', 'Doctor', 'Nurse', 'Reception'], view: 'laboratory' },
      },
      {
        path: 'diagnostics/critical-values',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Doctor', 'Laboratory', 'Laboratori'] },
        loadComponent: () =>
          import('./features/diagnostics/critical-values.page').then(
            (m) => m.CriticalValuesPage,
          ),
      },
      {
        path: 'diagnostics/sample-reception',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Laboratory', 'Laboratori'] },
        loadComponent: () =>
          import('./features/diagnostics/sample-reception.page').then(
            (m) => m.SampleReceptionPage,
          ),
      },
      {
        path: 'diagnostics/laboratory-orders',
        canActivate: [roleGuard],
        loadComponent: () =>
          import('./features/diagnostics/diagnostics.page').then(
            (m) => m.DiagnosticsPage,
          ),
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Laboratory', 'Doctor', 'Nurse', 'Reception'], view: 'laboratory-orders' },
      },
      {
        path: 'installments',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager'] },
        loadComponent: () =>
          import('./features/billing/billing.page').then(
            (m) => m.BillingPage,
          ),
      },
      {
        path: 'installments/:id',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager'] },
        loadComponent: () =>
          import('./features/patients/patient-billing.page').then(
            (m) => m.PatientBillingPage,
          ),
      },
      {
        path: 'patients/:id/installments',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Reception', 'Finance', 'Manager'] },
        loadComponent: () =>
          import('./features/patients/patient-billing.page').then(
            (m) => m.PatientBillingPage,
          ),
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/profile/profile.page').then(
            (m) => m.ProfilePage,
          ),
      },
      {
        path: 'admin/facilities',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/facilities/facilities.page').then(
            (m) => m.FacilitiesPage,
          ),
      },
      {
        path: 'admin/hospitals',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin'] },
        loadComponent: () =>
          import('./features/admin/hospitals/hospitals.page').then(
            (m) => m.HospitalsPage,
          ),
      },
      {
        path: 'admin/departments',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/departments/departments.page').then(
            (m) => m.DepartmentsPage,
          ),
      },
      {
        path: 'admin/menus',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/menus/menus.page').then(
            (m) => m.MenusPage,
          ),
      },
      {
        path: 'admin/permissions',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin'] },
        loadComponent: () => import('./features/admin/permissions/permissions.page').then((m) => m.PermissionsPage),
      },
      {
        path: 'admin/users',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/users/users.page').then(
            (m) => m.UsersPage,
          ),
      },
      {
        path: 'admin/staff',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/staff/staff.page').then(
            (m) => m.StaffPage,
          ),
      },
      {
        path: 'admin/localization',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/localization/localization.page').then(
            (m) => m.LocalizationPage,
          ),
      },
      {
        path: 'admin/assets',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () => import('./features/admin/assets/assets.page').then((m) => m.AssetsPage),
      },
      {
        path: 'admin/notification-templates',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/notification-templates/notification-templates.page').then((m) => m.NotificationTemplatesPage),
      },
      {
        path: 'admin/security',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () => import('./features/admin/security/account-security.page').then((m) => m.AccountSecurityPage),
      },
      {
        path: 'portal-messages',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse'] },
        loadComponent: () => import('./features/portal-messages/portal-inbox.page').then((m) => m.PortalInboxPage),
      },
      {
        path: 'admin/hospital-settings',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/hospital-settings/hospital-settings.page').then(
            (m) => m.HospitalSettingsPage,
          ),
      },
      {
        path: 'admin/audit',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/audit/audit.page').then(
            (m) => m.AuditPage,
          ),
      },
      {
        path: 'admin/services-config',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager'] },
        loadComponent: () =>
          import('./features/admin/services-config/services-config.page').then(
            (m) => m.ServicesConfigPage,
          ),
      },
      {
        path: 'admin/doctor-revenue-rules',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance'] },
        loadComponent: () =>
          import(
            './features/admin/doctor-revenue-rules/doctor-revenue-rules.page'
          ).then((m) => m.DoctorRevenueRulesPage),
      },
      {
        path: 'reports',
        pathMatch: 'full',
        loadComponent: () =>
          import('./features/reports/report-center.page').then(
            (m) => m.ReportCenterPage,
          ),
      },
      {
        path: 'reports/visits-per-doctor',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Finance', 'Pharmacist', 'Doctor'] },
        loadComponent: () =>
          import('./features/reports/visits-per-doctor.page').then(
            (m) => m.VisitsPerDoctorReportPage,
          ),
      },
      {
        path: 'reports/doctor-revenue',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Finance', 'Doctor'] },
        loadComponent: () =>
          import('./features/reports/doctor-revenue.page').then(
            (m) => m.DoctorRevenueReportPage,
          ),
      },
      {
        path: 'reports/patient-visits',
        canActivate: [roleGuard],
        data: { roles: ['SuperAdmin', 'HospitalAdmin', 'Manager', 'Reception', 'Doctor', 'Nurse', 'Laboratory'] },
        loadComponent: () =>
          import('./features/reports/patient-visits.page').then(
            (m) => m.PatientVisitsReportPage,
          ),
      },
    ],
  },
  {
    // Full-screen TV display for the waiting room (no sidebar / top bar).
    path: 'queue-display',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/queue/queue-display.page').then((m) => m.QueueDisplayPage),
  },
  {
    // Public check of printed certificates and referrals (no sign-in).
    path: 'verify/:code',
    loadComponent: () => import('./features/clinical-documents/verify.page').then((m) => m.VerifyDocumentPage),
  },
  {
    path: 'verify',
    loadComponent: () => import('./features/clinical-documents/verify.page').then((m) => m.VerifyDocumentPage),
  },
  {
    // Patient portal: own layout, Patient role only.
    path: 'portal/activate',
    loadComponent: () => import('./features/portal/portal-activate.page').then((m) => m.PortalActivatePage),
  },
  {
    path: 'portal',
    canActivate: [patientGuard],
    loadComponent: () => import('./features/portal/portal-layout.component').then((m) => m.PortalLayoutComponent),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./features/portal/portal-home.page').then((m) => m.PortalHomePage) },
      { path: 'appointments', loadComponent: () => import('./features/portal/portal-appointments.page').then((m) => m.PortalAppointmentsPage) },
      { path: 'book', loadComponent: () => import('./features/portal/portal-book.page').then((m) => m.PortalBookPage) },
      { path: 'results', loadComponent: () => import('./features/portal/portal-results.page').then((m) => m.PortalResultsPage) },
      { path: 'documents', loadComponent: () => import('./features/portal/portal-documents.page').then((m) => m.PortalDocumentsPage) },
      { path: 'messages', loadComponent: () => import('./features/portal/portal-messages.page').then((m) => m.PortalMessagesPage) },
      { path: 'profile', loadComponent: () => import('./features/portal/portal-profile.page').then((m) => m.PortalProfilePage) },
    ],
  },
  {
    path: 'auth/login',
    loadComponent: () =>
      import('./features/auth/login.page').then((m) => m.LoginPage),
  },
  {
    path: 'auth/forgot-password',
    loadComponent: () => import('./features/auth/password-reset.pages').then((m) => m.ForgotPasswordPage),
  },
  {
    path: 'auth/reset-password',
    loadComponent: () => import('./features/auth/password-reset.pages').then((m) => m.ResetPasswordPage),
  },
  { path: '**', redirectTo: '' },
];

