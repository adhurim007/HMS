import { FIELD_ERRORS, notBlankValidator, phoneValidator } from '../../../shared/forms/field-errors';
import { tr } from '../../../core/i18n/i18n.service';
import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule, ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { switchMap } from 'rxjs/operators';
import { StaffMemberDto, StaffTypeOption } from './staff.api';
import { StaffService } from './staff.service';
import { FacilitiesService } from '../facilities/facilities.service';
import { FacilityDto } from '../facilities/facilities.api';
import { DepartmentsService } from '../departments/departments.service';
import { DepartmentDto } from '../departments/departments.api';
import { AuthService } from '../../../core/services/auth.service';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';

@Component({
    selector: 'app-staff-page',
    imports: [CommonModule, FormsModule, ReactiveFormsModule, FIELD_ERRORS, RouterLink, TranslatePipe],
    templateUrl: './staff.page.html'
})
export class StaffPage implements OnInit {
  readonly staffTypes: StaffTypeOption[] = [
    { value: 1, label: tr('ui.doctor3') },
    { value: 2, label: tr('ui.nurse') },
    { value: 3, label: tr('ui.reception') },
    { value: 4, label: tr('ui.pharmacist') },
    { value: 5, label: tr('ui.finance') },
    { value: 6, label: tr('ui.manager') },
    { value: 99, label: tr('ui.other') },
  ];

  facilities: FacilityDto[] = [];
  departments: DepartmentDto[] = [];
  filteredDepartments: DepartmentDto[] = [];
  departmentFilterOptions: DepartmentDto[] = [];

  items: StaffMemberDto[] = [];
  totalCount = 0;
  pageNumber = 1;
  pageSize = 10;
  loading = false;

  search = '';
  staffTypeFilter: number | null = null;
  facilityFilter: number | null = null;
  departmentFilter: number | null = null;
  activeFilter: boolean | null = null;

  facilityFormInput = '';
  facilityFilterInput = '';
  readonly appRoles = [
    'Doctor',
    'Nurse',
    'Reception',
    'Pharmacist',
    'Finance',
    'Manager',
  ];

  readonly form = this.fb.group({
    fullName: ['', [Validators.required, notBlankValidator, Validators.maxLength(200)]],
    staffType: [3, Validators.required],
    phone: ['', phoneValidator],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8)]],
    appRole: ['Reception', Validators.required],
    facilityId: [null as number | null, Validators.required],
    departmentId: [null as number | null],
  });

  constructor(
    private readonly fb: FormBuilder,
    private readonly authService: AuthService,
    private readonly staffService: StaffService,
    private readonly facilitiesService: FacilitiesService,
    private readonly departmentsService: DepartmentsService,
  ) {}

  ngOnInit(): void {
    this.loadLookups();
    this.load();
  }

  private loadLookups(): void {
    this.facilitiesService
      .getFacilities({ pageNumber: 1, pageSize: 1000, sortBy: 'name', sortDesc: false })
      .subscribe({
        next: (res) => (this.facilities = res.items),
      });

    this.departmentsService
      .getDepartments({ pageNumber: 1, pageSize: 1000, sortBy: 'name', sortDesc: false })
      .subscribe({
        next: (res) => {
          this.departments = res.items;
          this.onFacilityChange();
          this.onFacilityFilterChange();
        },
      });
  }

  load(): void {
    this.loading = true;
    this.staffService
      .getStaff({
        pageNumber: this.pageNumber,
        pageSize: this.pageSize,
        search: this.search || null,
        staffType: this.staffTypeFilter,
        facilityId: this.facilityFilter,
        departmentId: this.departmentFilter,
        isActive: this.activeFilter,
      })
      .subscribe({
        next: (res) => {
          this.loading = false;
          this.items = res.items;
          this.totalCount = res.totalCount;
        },
        error: () => (this.loading = false),
      });
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const v = this.form.value;
    const email = (v.email ?? '').trim();
    const password = v.password ?? '';
    const appRole = v.appRole ?? this.getDefaultRoleForStaffType(Number(v.staffType));

    this.authService
      .createUser(email, password, appRole)
      .pipe(
        switchMap((createdUser) =>
          this.staffService.createStaff({
            fullName: v.fullName!,
            staffType: Number(v.staffType),
            phone: v.phone || null,
            email: email,
            userId: createdUser.id,
            departmentId: v.departmentId ?? null,
            facilityIds: v.facilityId != null ? [Number(v.facilityId)] : [],
          }),
        ),
      )
      .subscribe({
        next: () => {
          this.form.reset({
            fullName: '',
            staffType: 3,
            phone: '',
            email: '',
            password: '',
            appRole: 'Reception',
            facilityId: null,
            departmentId: null,
          });
          this.facilityFormInput = '';
          this.filteredDepartments = [];
          this.pageNumber = 1;
          this.load();
        },
      });
  }

  onStaffTypeChange(): void {
    const staffType = Number(this.form.value.staffType ?? 3);
    this.form.patchValue({ appRole: this.getDefaultRoleForStaffType(staffType) }, { emitEvent: false });
  }

  onFacilityChange(): void {
    const facilityId = this.form.value.facilityId ?? null;
    this.filteredDepartments = this.departments.filter((d) => d.facilityId === facilityId);
    const departmentId = this.form.value.departmentId ?? null;
    if (departmentId != null && !this.filteredDepartments.some((d) => d.id === departmentId)) {
      this.form.patchValue({ departmentId: null });
    }
  }

  onFacilityFormInputChanged(rawValue: string): void {
    const text = (rawValue ?? '').trim();
    if (!text) {
      this.form.patchValue({ facilityId: null });
      this.onFacilityChange();
      return;
    }
    const selected = this.facilities.find(
      (f) => this.getFacilityOptionLabel(f).toLowerCase() === text.toLowerCase(),
    );
    this.form.patchValue({ facilityId: selected?.id ?? null });
    this.onFacilityChange();
  }

  onFacilityFilterInputChanged(rawValue: string): void {
    const text = (rawValue ?? '').trim();
    if (!text) {
      this.facilityFilter = null;
    } else {
      const selected = this.facilities.find(
        (f) => this.getFacilityOptionLabel(f).toLowerCase() === text.toLowerCase(),
      );
      this.facilityFilter = selected?.id ?? null;
    }
    this.onFacilityFilterChange();
    this.applyFilters();
  }

  onFacilityFilterChange(): void {
    this.departmentFilterOptions = this.departments.filter(
      (d) => this.facilityFilter == null || d.facilityId === this.facilityFilter,
    );
    if (
      this.departmentFilter != null &&
      !this.departmentFilterOptions.some((d) => d.id === this.departmentFilter)
    ) {
      this.departmentFilter = null;
    }
  }

  applyFilters(): void {
    this.pageNumber = 1;
    this.load();
  }

  clearFilters(): void {
    this.search = '';
    this.staffTypeFilter = null;
    this.facilityFilter = null;
    this.departmentFilter = null;
    this.activeFilter = null;
    this.facilityFilterInput = '';
    this.onFacilityFilterChange();
    this.applyFilters();
  }

  changePage(delta: number): void {
    const next = this.pageNumber + delta;
    if (next < 1) return;
    const maxPage = Math.max(1, Math.ceil(this.totalCount / this.pageSize));
    if (next > maxPage) return;
    this.pageNumber = next;
    this.load();
  }

  toggleActive(item: StaffMemberDto): void {
    this.staffService.setActive(item.id, !item.isActive).subscribe({
      next: () => this.load(),
    });
  }

  getFacilityOptionLabel(facility: FacilityDto): string {
    return facility.code ? `${facility.name} (${facility.code})` : facility.name;
  }

  getFacilityNames(item: StaffMemberDto): string {
    if (!item.facilityIds?.length) return '-';
    return item.facilityIds
      .map((id) => this.facilities.find((f) => f.id === id)?.name ?? String(id))
      .join(', ');
  }

  getDepartmentName(id: number | null | undefined): string {
    if (id == null) return '-';
    return this.departments.find((d) => d.id === id)?.name ?? String(id);
  }

  getStaffTypeLabel(value: number): string {
    return this.staffTypes.find((s) => s.value === value)?.label ?? `Type ${value}`;
  }

  private getDefaultRoleForStaffType(staffType: number): string {
    switch (staffType) {
      case 1: return 'Doctor';
      case 2: return 'Nurse';
      case 3: return 'Reception';
      case 4: return 'Pharmacist';
      case 5: return 'Finance';
      case 6: return 'Manager';
      default: return 'Reception';
    }
  }
}
