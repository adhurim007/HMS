import { RoleDashboardKey } from './dashboard.api';

export interface Shortcut {
  /** Translation keys (core/i18n/locales). */
  labelKey: string;
  hintKey: string;
  icon: string;
  route: string;
  query?: Record<string, string>;
  /** Colour of the icon tile. */
  accent: 'primary' | 'success' | 'info' | 'warning' | 'danger' | 'secondary' | 'dark';
}

export const ROLE_META: Record<RoleDashboardKey, { labelKey: string; icon: string }> = {
  management: { labelKey: 'dashboard.role.management', icon: 'ri-building-2-line' },
  doctor: { labelKey: 'dashboard.role.doctor', icon: 'ri-stethoscope-line' },
  nurse: { labelKey: 'dashboard.role.nurse', icon: 'ri-heart-pulse-line' },
  reception: { labelKey: 'dashboard.role.reception', icon: 'ri-customer-service-2-line' },
  finance: { labelKey: 'dashboard.role.finance', icon: 'ri-money-euro-circle-line' },
  pharmacy: { labelKey: 'dashboard.role.pharmacy', icon: 'ri-capsule-line' },
  laboratory: { labelKey: 'dashboard.role.laboratory', icon: 'ri-test-tube-line' },
};

/** The modules each role uses most, in the order they reach for them. */
export const ROLE_SHORTCUTS: Record<RoleDashboardKey, Shortcut[]> = {
  management: [
    { labelKey: 'dashboard.shortcut.patients', hintKey: 'dashboard.hint.registerSearch', icon: 'ri-user-heart-line', route: '/patients', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.bedBoard', hintKey: 'dashboard.hint.occupancy', icon: 'ri-hotel-bed-line', route: '/inpatient', accent: 'info' },
    { labelKey: 'dashboard.shortcut.billing', hintKey: 'dashboard.hint.invoices', icon: 'ri-bill-line', route: '/billing', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.reports', hintKey: 'dashboard.hint.allReports', icon: 'ri-bar-chart-box-line', route: '/reports', accent: 'success' },
    { labelKey: 'dashboard.shortcut.staff', hintKey: 'dashboard.hint.teamRoles', icon: 'ri-team-line', route: '/admin/staff', accent: 'secondary' },
    { labelKey: 'dashboard.shortcut.auditLog', hintKey: 'dashboard.hint.whoChangedWhat', icon: 'ri-shield-check-line', route: '/admin/audit', accent: 'dark' },
  ],
  doctor: [
    { labelKey: 'myDay.title', hintKey: 'myDay.hint', icon: 'ri-sun-line', route: '/my-day', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.waitingRoom', hintKey: 'dashboard.hint.callNextPatient', icon: 'ri-megaphone-line', route: '/queue', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.appointments', hintKey: 'dashboard.hint.mySchedule', icon: 'ri-calendar-check-line', route: '/appointments', accent: 'info' },
    { labelKey: 'dashboard.shortcut.visits', hintKey: 'dashboard.hint.notesDiagnosis', icon: 'ri-stethoscope-line', route: '/visits', accent: 'success' },
    { labelKey: 'dashboard.shortcut.prescriptions', hintKey: 'dashboard.hint.writeReview', icon: 'ri-capsule-line', route: '/prescriptions', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.labResults', hintKey: 'dashboard.hint.ordersReports', icon: 'ri-test-tube-line', route: '/diagnostics/laboratory-orders', accent: 'danger' },
    { labelKey: 'dashboard.shortcut.myInpatients', hintKey: 'dashboard.hint.bedBoard', icon: 'ri-hotel-bed-line', route: '/inpatient', accent: 'secondary' },
  ],
  nurse: [
    { labelKey: 'dashboard.shortcut.bedBoard', hintKey: 'dashboard.hint.admitTransfer', icon: 'ri-hotel-bed-line', route: '/inpatient', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.waitingRoom', hintKey: 'dashboard.hint.triageCall', icon: 'ri-team-line', route: '/queue', accent: 'info' },
    { labelKey: 'dashboard.shortcut.patients', hintKey: 'dashboard.hint.vitalSigns', icon: 'ri-heart-pulse-line', route: '/patients', accent: 'danger' },
    { labelKey: 'dashboard.shortcut.labWorkflow', hintKey: 'dashboard.hint.samples', icon: 'ri-test-tube-line', route: '/diagnostics/laboratory-workflow', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.appointments', hintKey: 'dashboard.hint.todaySList', icon: 'ri-calendar-event-line', route: '/appointments', accent: 'success' },
  ],
  reception: [
    { labelKey: 'dashboard.shortcut.newPatient', hintKey: 'dashboard.hint.register', icon: 'ri-user-add-line', route: '/patients', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.bookAppointment', hintKey: 'dashboard.hint.findASlot', icon: 'ri-calendar-event-line', route: '/appointments/calendar', accent: 'info' },
    { labelKey: 'dashboard.shortcut.checkin', hintKey: 'dashboard.hint.issueTicket', icon: 'ri-ticket-2-line', route: '/queue', accent: 'success' },
    { labelKey: 'dashboard.shortcut.billing', hintKey: 'dashboard.hint.invoicePay', icon: 'ri-bill-line', route: '/billing', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.cashRegister', hintKey: 'dashboard.hint.myShift', icon: 'ri-safe-2-line', route: '/cash-register', accent: 'dark' },
    { labelKey: 'dashboard.shortcut.tvDisplay', hintKey: 'dashboard.hint.waitingRoom', icon: 'ri-tv-2-line', route: '/queue-display', accent: 'secondary' },
  ],
  finance: [
    { labelKey: 'dashboard.shortcut.billing', hintKey: 'dashboard.hint.invoices', icon: 'ri-bill-line', route: '/billing', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.cashRegister', hintKey: 'dashboard.hint.shifts', icon: 'ri-safe-2-line', route: '/cash-register', accent: 'dark' },
    { labelKey: 'dashboard.shortcut.installments', hintKey: 'dashboard.hint.paymentPlans', icon: 'ri-calendar-todo-line', route: '/installments', accent: 'info' },
    { labelKey: 'dashboard.shortcut.reports', hintKey: 'dashboard.hint.revenueAgingZ', icon: 'ri-bar-chart-box-line', route: '/reports', accent: 'success' },
    { labelKey: 'dashboard.shortcut.doctorRevenue', hintKey: 'dashboard.hint.report', icon: 'ri-funds-line', route: '/reports/doctor-revenue', accent: 'success' },
    { labelKey: 'dashboard.shortcut.revenueRules', hintKey: 'dashboard.hint.doctorShare', icon: 'ri-percent-line', route: '/admin/doctor-revenue-rules', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.servicePrices', hintKey: 'dashboard.hint.catalogue', icon: 'ri-price-tag-3-line', route: '/admin/service-catalog', accent: 'secondary' },
  ],
  pharmacy: [
    { labelKey: 'dashboard.shortcut.sell', hintKey: 'dashboard.hint.pharmacySale', icon: 'ri-shopping-cart-2-line', route: '/pharmacy/sales', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.prescriptions', hintKey: 'dashboard.hint.dispense', icon: 'ri-capsule-line', route: '/prescriptions', accent: 'success' },
    { labelKey: 'dashboard.shortcut.stock', hintKey: 'dashboard.hint.batchesExpiry', icon: 'ri-archive-line', route: '/pharmacy/stock', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.purchaseOrders', hintKey: 'dashboard.hint.reorderReceive', icon: 'ri-truck-line', route: '/pharmacy/orders', accent: 'info' },
    { labelKey: 'dashboard.shortcut.products', hintKey: 'dashboard.hint.pricesReorder', icon: 'ri-medicine-bottle-line', route: '/pharmacy/products', accent: 'secondary' },
  ],
  laboratory: [
    { labelKey: 'dashboard.shortcut.workflow', hintKey: 'dashboard.hint.sampleResult', icon: 'ri-flask-line', route: '/diagnostics/laboratory-workflow', accent: 'primary' },
    { labelKey: 'dashboard.shortcut.orders', hintKey: 'dashboard.hint.allOrders', icon: 'ri-file-list-3-line', route: '/diagnostics/laboratory-orders', accent: 'info' },
    { labelKey: 'labBarcode.reception', hintKey: 'labBarcode.scanTubes', icon: 'ri-barcode-line', route: '/diagnostics/sample-reception', accent: 'warning' },
    { labelKey: 'dashboard.shortcut.testCatalogue', hintKey: 'dashboard.hint.testsPrices', icon: 'ri-test-tube-line', route: '/diagnostics/test-catalog', accent: 'success' },
    { labelKey: 'dashboard.shortcut.patients', hintKey: 'dashboard.hint.history', icon: 'ri-user-search-line', route: '/patients', accent: 'secondary' },
  ],
};
