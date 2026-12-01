import { RoleDashboardKey } from './dashboard.api';

export interface Shortcut {
  label: string;
  hint: string;
  icon: string;
  route: string;
  query?: Record<string, string>;
  /** Accent for the icon tile (Velzon colour name). */
  accent: 'primary' | 'success' | 'info' | 'warning' | 'danger' | 'secondary' | 'dark';
}

export const ROLE_META: Record<RoleDashboardKey, { label: string; icon: string }> = {
  management: { label: 'Management', icon: 'ri-building-2-line' },
  doctor: { label: 'Doctor', icon: 'ri-stethoscope-line' },
  nurse: { label: 'Nurse', icon: 'ri-heart-pulse-line' },
  reception: { label: 'Reception', icon: 'ri-customer-service-2-line' },
  finance: { label: 'Finance', icon: 'ri-money-euro-circle-line' },
  pharmacy: { label: 'Pharmacy', icon: 'ri-capsule-line' },
  laboratory: { label: 'Laboratory', icon: 'ri-test-tube-line' },
};

/** The modules each role uses most, in the order they reach for them. */
export const ROLE_SHORTCUTS: Record<RoleDashboardKey, Shortcut[]> = {
  management: [
    { label: 'Patients', hint: 'Register & search', icon: 'ri-user-heart-line', route: '/patients', accent: 'primary' },
    { label: 'Bed board', hint: 'Occupancy', icon: 'ri-hotel-bed-line', route: '/inpatient', accent: 'info' },
    { label: 'Billing', hint: 'Invoices', icon: 'ri-bill-line', route: '/billing', accent: 'warning' },
    { label: 'Reports', hint: 'All reports', icon: 'ri-bar-chart-box-line', route: '/reports', accent: 'success' },
    { label: 'Staff', hint: 'Team & roles', icon: 'ri-team-line', route: '/admin/staff', accent: 'secondary' },
    { label: 'Audit log', hint: 'Who changed what', icon: 'ri-shield-check-line', route: '/admin/audit', accent: 'dark' },
  ],
  doctor: [
    { label: 'Waiting room', hint: 'Call next patient', icon: 'ri-megaphone-line', route: '/queue', accent: 'primary' },
    { label: 'Appointments', hint: 'My schedule', icon: 'ri-calendar-check-line', route: '/appointments', accent: 'info' },
    { label: 'Visits', hint: 'Notes & diagnosis', icon: 'ri-stethoscope-line', route: '/visits', accent: 'success' },
    { label: 'Prescriptions', hint: 'Write & review', icon: 'ri-capsule-line', route: '/prescriptions', accent: 'warning' },
    { label: 'Lab results', hint: 'Orders & reports', icon: 'ri-test-tube-line', route: '/diagnostics/laboratory-orders', accent: 'danger' },
    { label: 'My inpatients', hint: 'Bed board', icon: 'ri-hotel-bed-line', route: '/inpatient', accent: 'secondary' },
  ],
  nurse: [
    { label: 'Bed board', hint: 'Admit, transfer', icon: 'ri-hotel-bed-line', route: '/inpatient', accent: 'primary' },
    { label: 'Waiting room', hint: 'Triage & call', icon: 'ri-team-line', route: '/queue', accent: 'info' },
    { label: 'Patients', hint: 'Vital signs', icon: 'ri-heart-pulse-line', route: '/patients', accent: 'danger' },
    { label: 'Lab workflow', hint: 'Samples', icon: 'ri-test-tube-line', route: '/diagnostics/laboratory-workflow', accent: 'warning' },
    { label: 'Appointments', hint: "Today's list", icon: 'ri-calendar-event-line', route: '/appointments', accent: 'success' },
  ],
  reception: [
    { label: 'New patient', hint: 'Register', icon: 'ri-user-add-line', route: '/patients', accent: 'primary' },
    { label: 'Book appointment', hint: 'Find a slot', icon: 'ri-calendar-event-line', route: '/appointments', accent: 'info' },
    { label: 'Check-in', hint: 'Issue ticket', icon: 'ri-ticket-2-line', route: '/queue', accent: 'success' },
    { label: 'Billing', hint: 'Invoice & pay', icon: 'ri-bill-line', route: '/billing', accent: 'warning' },
    { label: 'Cash register', hint: 'My shift', icon: 'ri-safe-2-line', route: '/cash-register', accent: 'dark' },
    { label: 'TV display', hint: 'Waiting room', icon: 'ri-tv-2-line', route: '/queue-display', accent: 'secondary' },
  ],
  finance: [
    { label: 'Billing', hint: 'Invoices', icon: 'ri-bill-line', route: '/billing', accent: 'primary' },
    { label: 'Cash register', hint: 'Shifts', icon: 'ri-safe-2-line', route: '/cash-register', accent: 'dark' },
    { label: 'Installments', hint: 'Payment plans', icon: 'ri-calendar-todo-line', route: '/installments', accent: 'info' },
    { label: 'Reports', hint: 'Revenue, aging, Z', icon: 'ri-bar-chart-box-line', route: '/reports', accent: 'success' },
    { label: 'Doctor revenue', hint: 'Report', icon: 'ri-funds-line', route: '/reports/doctor-revenue', accent: 'success' },
    { label: 'Revenue rules', hint: 'Doctor share', icon: 'ri-percent-line', route: '/admin/doctor-revenue-rules', accent: 'warning' },
    { label: 'Service prices', hint: 'Catalogue', icon: 'ri-price-tag-3-line', route: '/admin/service-catalog', accent: 'secondary' },
  ],
  pharmacy: [
    { label: 'Sell', hint: 'Pharmacy sale', icon: 'ri-shopping-cart-2-line', route: '/pharmacy/sales', accent: 'primary' },
    { label: 'Prescriptions', hint: 'Dispense', icon: 'ri-capsule-line', route: '/prescriptions', accent: 'success' },
    { label: 'Stock', hint: 'Batches & expiry', icon: 'ri-archive-line', route: '/pharmacy/stock', accent: 'warning' },
    { label: 'Purchase orders', hint: 'Reorder & receive', icon: 'ri-truck-line', route: '/pharmacy/orders', accent: 'info' },
    { label: 'Products', hint: 'Prices & reorder', icon: 'ri-medicine-bottle-line', route: '/pharmacy/products', accent: 'secondary' },
  ],
  laboratory: [
    { label: 'Workflow', hint: 'Sample → result', icon: 'ri-flask-line', route: '/diagnostics/laboratory-workflow', accent: 'primary' },
    { label: 'Orders', hint: 'All orders', icon: 'ri-file-list-3-line', route: '/diagnostics/laboratory-orders', accent: 'info' },
    { label: 'Test catalogue', hint: 'Tests & prices', icon: 'ri-test-tube-line', route: '/diagnostics/test-catalog', accent: 'success' },
    { label: 'Patients', hint: 'History', icon: 'ri-user-search-line', route: '/patients', accent: 'secondary' },
  ],
};
