import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { I18nService } from '../../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DrawerComponent, FeedbackService, PageHeaderComponent, StatCardComponent } from '../../../shared/ui';
import { FacilitiesService } from '../facilities/facilities.service';
import { FacilityDto } from '../facilities/facilities.api';
import { DepartmentsService } from '../departments/departments.service';
import { DepartmentDto } from '../departments/departments.api';
import {
  AssetsService, AssetsSummary, EQUIPMENT_STATUS_KEYS, Equipment, EquipmentBody, EquipmentStatus, MAINTENANCE_KIND_KEYS,
  MaintenanceBody, MaintenanceKind, MaintenanceRecord, ROOM_KIND_KEYS, ROOM_STATUS_KEYS, Room, RoomBody, RoomKind, RoomStatus,
} from './assets.api';

type Tab = 'equipment' | 'due' | 'rooms';

function todayIso(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

function text(v: string | null | undefined): string | null {
  const s = (v ?? '').trim();
  return s ? s : null;
}

/** Number typed into a text input: empty → null, otherwise a finite number or NaN. */
function num(v: string | number | null | undefined): number | null {
  const s = String(v ?? '').trim().replace(',', '.');
  return s === '' ? null : Number(s);
}

interface StatusForm {
  target: 'room' | 'equipment';
  id: number;
  name: string;
  status: number;
  note: string;
}

/** Rooms and equipment register: inventory, status, maintenance plan and history. */
@Component({
  selector: 'app-assets-page',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DatePipe, DecimalPipe, TranslatePipe, DrawerComponent, PageHeaderComponent, StatCardComponent],
  styles: [`
    .s0 { background: #dcfce7; color: #166534; } .s1 { background: #e0f2fe; color: #075985; } .s2 { background: #fee2e2; color: #991b1b; }
    .s3 { background: #f1f5f9; color: #475569; }
    .r0 { background: #dcfce7; color: #166534; } .r1 { background: #e0f2fe; color: #075985; } .r2 { background: #fef3c7; color: #92400e; }
    .r3 { background: #ffedd5; color: #9a3412; } .r4 { background: #fee2e2; color: #991b1b; }
    .pill { display: inline-block; font-size: .75rem; border-radius: 1rem; padding: .1rem .5rem; white-space: nowrap; }
  `],
  template: `
<div class="container-fluid py-3">
  <hms-page-header [title]="'assets.title' | t" [subtitle]="'assets.subtitle' | t">
    @if (canManage()) {
      <button type="button" class="btn btn-outline-secondary btn-sm" (click)="openRoom(null)"><i class="ri-door-line me-1" aria-hidden="true"></i>{{ 'assets.addRoom' | t }}</button>
      <button type="button" class="btn btn-primary btn-sm" (click)="openEquipment(null)"><i class="ri-add-line me-1" aria-hidden="true"></i>{{ 'assets.addEquipment' | t }}</button>
    }
  </hms-page-header>

  @if (summary(); as s) {
    <div class="row g-3 mb-3">
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'assets.stats.rooms' | t" [value]="s.rooms" icon="ri-door-line"
        [note]="('assets.stats.available' | t) + ': ' + s.roomsAvailable" [chip]="s.roomsOutOfUse ? (s.roomsOutOfUse + ' ' + ('assets.stats.outOfUse' | t)) : null" chipTone="warning" /></div>
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'assets.stats.equipment' | t" [value]="s.equipment" icon="ri-stethoscope-line"
        [chip]="s.equipmentOutOfOrder ? (s.equipmentOutOfOrder + ' ' + ('assets.stats.outOfOrder' | t)) : null" chipTone="danger" /></div>
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'assets.stats.overdue' | t" [value]="s.maintenanceOverdue" icon="ri-alarm-warning-line"
        [chipTone]="s.maintenanceOverdue ? 'danger' : 'success'" [chip]="s.maintenanceOverdue ? ('assets.stats.actNow' | t) : ('assets.stats.upToDate' | t)" /></div>
      <div class="col-6 col-lg-3"><hms-stat-card [label]="'assets.stats.dueSoon' | t" [value]="s.maintenanceDueSoon" icon="ri-calendar-event-line"
        [note]="('assets.stats.warranties' | t) + ': ' + s.warrantiesEndingSoon" /></div>
    </div>
  }

  <ul class="nav nav-tabs mb-3">
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="tab() === 'equipment'" (click)="setTab('equipment')">{{ 'assets.tabs.equipment' | t }}</button></li>
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="tab() === 'due'" (click)="setTab('due')">
      {{ 'assets.tabs.due' | t }} @if (dueCount()) { <span class="badge bg-danger ms-1">{{ dueCount() }}</span> }</button></li>
    <li class="nav-item"><button type="button" class="nav-link" [class.active]="tab() === 'rooms'" (click)="setTab('rooms')">{{ 'assets.tabs.rooms' | t }}</button></li>
  </ul>

  @if (error()) { <div class="alert alert-danger py-2" role="alert">{{ error() }}</div> }

  <div class="d-flex flex-wrap gap-2 mb-2">
    <select class="form-select form-select-sm w-auto" [ngModel]="facilityId()" (ngModelChange)="facilityId.set($event); load()" [attr.aria-label]="'assets.facility' | t">
      <option [ngValue]="null">{{ 'assets.allFacilities' | t }}</option>
      @for (f of facilities(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }
    </select>
    @if (tab() === 'equipment') {
      <select class="form-select form-select-sm w-auto" [ngModel]="status()" (ngModelChange)="status.set($event); load()" [attr.aria-label]="'assets.status' | t">
        <option [ngValue]="null">{{ 'assets.activeEquipment' | t }}</option>
        @for (k of equipmentStatuses; track k) { <option [ngValue]="k">{{ equipmentStatusKey(k) | t }}</option> }
      </select>
      <input type="search" class="form-control form-control-sm w-auto" [placeholder]="'assets.searchPlaceholder' | t" [ngModel]="search()"
        (ngModelChange)="search.set($event)" (keyup.enter)="load()" [attr.aria-label]="'common.search' | t" />
      <button type="button" class="btn btn-sm btn-light" (click)="load()">{{ 'common.search' | t }}</button>
    }
    @if (tab() === 'due') {
      <select class="form-select form-select-sm w-auto" [ngModel]="dueDays()" (ngModelChange)="dueDays.set($event); load()" [attr.aria-label]="'assets.dueWithin' | t">
        @for (d of [0, 7, 30, 90]; track d) { <option [ngValue]="d">{{ d === 0 ? ('assets.overdueOnly' | t) : (('assets.dueWithin' | t) + ' ' + d + ' ' + ('assets.days' | t)) }}</option> }
      </select>
    }
    @if (tab() === 'rooms') {
      <div class="form-check align-self-center ms-1">
        <input id="inactive" type="checkbox" class="form-check-input" [ngModel]="includeInactive()" (ngModelChange)="includeInactive.set($event); load()" />
        <label class="form-check-label small" for="inactive">{{ 'assets.showInactive' | t }}</label>
      </div>
    }
  </div>

  @if (tab() !== 'rooms') {
    <div class="table-responsive card">
      <table class="table table-sm table-hover align-middle mb-0">
        <thead><tr>
          <th>{{ 'assets.inventoryNumber' | t }}</th><th>{{ 'assets.name' | t }}</th><th>{{ 'assets.location' | t }}</th>
          <th>{{ 'assets.status' | t }}</th><th>{{ 'assets.lastService' | t }}</th><th>{{ 'assets.nextService' | t }}</th><th>{{ 'assets.warranty' | t }}</th><th></th>
        </tr></thead>
        <tbody>
          @for (e of equipment(); track e.id) {
            <tr>
              <td class="font-monospace small">{{ e.inventoryNumber }}</td>
              <td><div class="fw-semibold">{{ e.name }}</div>
                <div class="small text-muted">{{ [e.category, e.manufacturer, e.model].filter(isSet).join(' · ') }}@if (e.serialNumber) { · SN {{ e.serialNumber }} }</div></td>
              <td class="small">{{ e.facilityName }}@if (e.roomName) { <br /><span class="text-muted">{{ e.roomName }}</span> }</td>
              <td><span class="pill s{{ e.status }}">{{ equipmentStatusKey(e.status) | t }}</span>
                @if (e.statusNote) { <div class="small text-muted">{{ e.statusNote }}</div> }</td>
              <td class="small">{{ e.lastMaintenanceOn ? (e.lastMaintenanceOn | date: 'dd.MM.yyyy') : '—' }}</td>
              <td class="small">
                @if (e.nextMaintenanceDue) {
                  <span [class.text-danger]="e.isOverdue" [class.fw-semibold]="e.isOverdue || (e.dueInDays ?? 99) <= 7">{{ e.nextMaintenanceDue | date: 'dd.MM.yyyy' }}</span>
                  <div class="text-muted">{{ dueText(e) }}</div>
                } @else { <span class="text-muted">{{ 'assets.noPlan' | t }}</span> }
              </td>
              <td class="small">@if (e.warrantyUntil) { <span [class.text-muted]="!e.warrantyActive">{{ e.warrantyUntil | date: 'dd.MM.yyyy' }}</span> } @else { — }</td>
              <td class="text-end text-nowrap">
                <button type="button" class="btn btn-sm btn-light" (click)="openHistory(e)" [attr.aria-label]="'assets.maintenance' | t" [title]="'assets.maintenance' | t"><i class="ri-tools-line" aria-hidden="true"></i></button>
                @if (e.status !== 3) {
                  <button type="button" class="btn btn-sm btn-light" (click)="openStatus('equipment', e.id, e.name, e.status)" [attr.aria-label]="'assets.changeStatus' | t" [title]="'assets.changeStatus' | t"><i class="ri-flag-line" aria-hidden="true"></i></button>
                  @if (canManage()) { <button type="button" class="btn btn-sm btn-light" (click)="openEquipment(e)" [attr.aria-label]="'common.edit' | t" [title]="'common.edit' | t"><i class="ri-pencil-line" aria-hidden="true"></i></button> }
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="8" class="text-center text-muted py-4">{{ (loading() ? 'common.loading' : (tab() === 'due' ? 'assets.nothingDue' : 'assets.noEquipment')) | t }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  } @else {
    <div class="table-responsive card">
      <table class="table table-sm table-hover align-middle mb-0">
        <thead><tr>
          <th>{{ 'assets.code' | t }}</th><th>{{ 'assets.name' | t }}</th><th>{{ 'assets.kind' | t }}</th><th>{{ 'assets.location' | t }}</th>
          <th>{{ 'assets.status' | t }}</th><th class="text-end">{{ 'assets.tabs.equipment' | t }}</th><th></th>
        </tr></thead>
        <tbody>
          @for (r of rooms(); track r.id) {
            <tr [class.text-muted]="!r.isActive">
              <td class="font-monospace small">{{ r.code ?? '—' }}</td>
              <td class="fw-semibold">{{ r.name }}@if (!r.isActive) { <span class="badge bg-secondary ms-1">{{ 'assets.inactive' | t }}</span> }</td>
              <td class="small">{{ roomKindKey(r.kind) | t }}</td>
              <td class="small">{{ r.facilityName }}@if (r.floor) { · {{ 'assets.floor' | t }} {{ r.floor }} }@if (r.departmentName) { <br /><span class="text-muted">{{ r.departmentName }}</span> }</td>
              <td><span class="pill r{{ r.status }}">{{ roomStatusKey(r.status) | t }}</span>
                @if (r.statusNote) { <div class="small text-muted">{{ r.statusNote }}</div> }</td>
              <td class="text-end">{{ r.equipmentCount }}</td>
              <td class="text-end text-nowrap">
                @if (r.isActive) {
                  <button type="button" class="btn btn-sm btn-light" (click)="openStatus('room', r.id, r.name, r.status)" [attr.aria-label]="'assets.changeStatus' | t" [title]="'assets.changeStatus' | t"><i class="ri-flag-line" aria-hidden="true"></i></button>
                }
                @if (canManage()) { <button type="button" class="btn btn-sm btn-light" (click)="openRoom(r)" [attr.aria-label]="'common.edit' | t" [title]="'common.edit' | t"><i class="ri-pencil-line" aria-hidden="true"></i></button> }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="7" class="text-center text-muted py-4">{{ (loading() ? 'common.loading' : 'assets.noRooms') | t }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  }
</div>

<!-- Room form -->
<hms-drawer [open]="roomOpen()" [title]="(room.id ? 'assets.editRoom' : 'assets.addRoom') | t" (closed)="roomOpen.set(false)">
  <div class="mb-2">
    <label class="form-label" for="rm-fac">{{ 'assets.facility' | t }} *</label>
    <select id="rm-fac" class="form-select" [(ngModel)]="room.facilityId" (ngModelChange)="room.departmentId = null">
      @for (f of facilities(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }
    </select>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-8"><label class="form-label" for="rm-name">{{ 'assets.name' | t }} *</label>
      <input id="rm-name" class="form-control" maxlength="150" [(ngModel)]="room.name" /></div>
    <div class="col-4"><label class="form-label" for="rm-code">{{ 'assets.code' | t }}</label>
      <input id="rm-code" class="form-control text-uppercase" maxlength="30" [(ngModel)]="room.code" /></div>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-8"><label class="form-label" for="rm-kind">{{ 'assets.kind' | t }}</label>
      <select id="rm-kind" class="form-select" [(ngModel)]="room.kind">
        @for (k of roomKinds; track k) { <option [ngValue]="k">{{ roomKindKey(k) | t }}</option> }
      </select></div>
    <div class="col-4"><label class="form-label" for="rm-floor">{{ 'assets.floor' | t }}</label>
      <input id="rm-floor" class="form-control" maxlength="30" [(ngModel)]="room.floor" /></div>
  </div>
  <div class="mb-2">
    <label class="form-label" for="rm-dep">{{ 'assets.department' | t }}</label>
    <select id="rm-dep" class="form-select" [(ngModel)]="room.departmentId">
      <option [ngValue]="null">—</option>
      @for (d of departmentsOf(room.facilityId); track d.id) { <option [ngValue]="d.id">{{ d.name }}</option> }
    </select>
  </div>
  <div class="mb-2">
    <label class="form-label" for="rm-note">{{ 'assets.note' | t }}</label>
    <textarea id="rm-note" class="form-control" rows="2" maxlength="500" [(ngModel)]="room.note"></textarea>
  </div>
  @if (room.id) {
    <div class="form-check mb-2">
      <input id="rm-active" type="checkbox" class="form-check-input" [(ngModel)]="room.isActive" />
      <label class="form-check-label" for="rm-active">{{ 'assets.active' | t }}</label>
    </div>
  }
  @if (formError()) { <div class="alert alert-danger py-2 small" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="roomOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="saveRoom()">{{ 'common.save' | t }}</button>
  </div>
</hms-drawer>

<!-- Equipment form -->
<hms-drawer [open]="equipmentOpen()" size="wide" [title]="(eq.id ? 'assets.editEquipment' : 'assets.addEquipment') | t" (closed)="equipmentOpen.set(false)">
  <div class="row g-2 mb-2">
    <div class="col-md-8"><label class="form-label" for="eq-name">{{ 'assets.name' | t }} *</label>
      <input id="eq-name" class="form-control" maxlength="200" [(ngModel)]="eq.name" /></div>
    <div class="col-md-4"><label class="form-label" for="eq-inv">{{ 'assets.inventoryNumber' | t }} *</label>
      <input id="eq-inv" class="form-control text-uppercase" maxlength="50" [(ngModel)]="eq.inventoryNumber" /></div>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-md-6"><label class="form-label" for="eq-fac">{{ 'assets.facility' | t }} *</label>
      <select id="eq-fac" class="form-select" [(ngModel)]="eq.facilityId" (ngModelChange)="eq.roomId = null">
        @for (f of facilities(); track f.id) { <option [ngValue]="f.id">{{ f.name }}</option> }
      </select></div>
    <div class="col-md-6"><label class="form-label" for="eq-room">{{ 'assets.room' | t }}</label>
      <select id="eq-room" class="form-select" [(ngModel)]="eq.roomId">
        <option [ngValue]="null">—</option>
        @for (r of roomsOf(eq.facilityId); track r.id) { <option [ngValue]="r.id">{{ r.name }}</option> }
      </select></div>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-md-4"><label class="form-label" for="eq-cat">{{ 'assets.category' | t }}</label>
      <input id="eq-cat" class="form-control" maxlength="100" [(ngModel)]="eq.category" /></div>
    <div class="col-md-4"><label class="form-label" for="eq-man">{{ 'assets.manufacturer' | t }}</label>
      <input id="eq-man" class="form-control" maxlength="150" [(ngModel)]="eq.manufacturer" /></div>
    <div class="col-md-4"><label class="form-label" for="eq-model">{{ 'assets.model' | t }}</label>
      <input id="eq-model" class="form-control" maxlength="150" [(ngModel)]="eq.model" /></div>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-md-4"><label class="form-label" for="eq-sn">{{ 'assets.serialNumber' | t }}</label>
      <input id="eq-sn" class="form-control" maxlength="100" [(ngModel)]="eq.serialNumber" /></div>
    <div class="col-md-4"><label class="form-label" for="eq-bought">{{ 'assets.purchaseDate' | t }}</label>
      <input id="eq-bought" type="date" class="form-control" [max]="today" [(ngModel)]="eq.purchaseDate" /></div>
    <div class="col-md-4"><label class="form-label" for="eq-war">{{ 'assets.warrantyUntil' | t }}</label>
      <input id="eq-war" type="date" class="form-control" [(ngModel)]="eq.warrantyUntil" /></div>
  </div>
  <div class="row g-2 mb-2">
    <div class="col-md-4"><label class="form-label" for="eq-int">{{ 'assets.interval' | t }}</label>
      <input id="eq-int" class="form-control" inputmode="numeric" [(ngModel)]="eqInterval" [placeholder]="'assets.intervalPlaceholder' | t" /></div>
    <div class="col-md-4"><label class="form-label" for="eq-next">{{ 'assets.nextService' | t }}</label>
      <input id="eq-next" type="date" class="form-control" [(ngModel)]="eq.nextMaintenanceDue" /></div>
    <div class="col-12 form-text">{{ 'assets.planHint' | t }}</div>
  </div>
  <div class="mb-2">
    <label class="form-label" for="eq-note">{{ 'assets.note' | t }}</label>
    <textarea id="eq-note" class="form-control" rows="2" maxlength="1000" [(ngModel)]="eq.note"></textarea>
  </div>
  @if (formError()) { <div class="alert alert-danger py-2 small" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="equipmentOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="saveEquipment()">{{ 'common.save' | t }}</button>
  </div>
</hms-drawer>

<!-- Status -->
<hms-drawer [open]="statusOpen()" [title]="'assets.changeStatus' | t" [subtitle]="st.name" (closed)="statusOpen.set(false)">
  <div class="mb-2">
    <label class="form-label" for="st-status">{{ 'assets.status' | t }}</label>
    <select id="st-status" class="form-select" [(ngModel)]="st.status">
      @if (st.target === 'room') {
        @for (k of roomStatuses; track k) { @if (canManage() || k < 3) { <option [ngValue]="k">{{ roomStatusKey(k) | t }}</option> } }
      } @else {
        @for (k of equipmentStatuses; track k) { @if (canManage() || k === 2) { <option [ngValue]="k">{{ equipmentStatusKey(k) | t }}</option> } }
      }
    </select>
    @if (!canManage()) { <div class="form-text">{{ (st.target === 'room' ? 'assets.staffRoomHint' : 'assets.staffFaultHint') | t }}</div> }
    @if (st.target === 'equipment' && st.status === 3) { <div class="alert alert-warning py-2 small mt-2 mb-0">{{ 'assets.retireWarning' | t }}</div> }
  </div>
  <div class="mb-2">
    <label class="form-label" for="st-note">{{ 'assets.reason' | t }}</label>
    <input id="st-note" class="form-control" maxlength="300" [(ngModel)]="st.note" />
  </div>
  @if (formError()) { <div class="alert alert-danger py-2 small" role="alert">{{ formError() }}</div> }
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="statusOpen.set(false)">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="saveStatus()">{{ 'common.save' | t }}</button>
  </div>
</hms-drawer>

<!-- Maintenance history and new record -->
<hms-drawer [open]="historyOpen()" size="wide" [title]="'assets.maintenance' | t" [subtitle]="selected() ? (selected()!.inventoryNumber + ' · ' + selected()!.name) : null" (closed)="historyOpen.set(false)">
  @if (canManage() && selected()?.status !== 3) {
    <div class="card card-body mb-3">
      <h6 class="mb-2">{{ 'assets.recordService' | t }}</h6>
      <div class="row g-2 mb-2">
        <div class="col-md-4"><label class="form-label" for="mt-kind">{{ 'assets.kind' | t }}</label>
          <select id="mt-kind" class="form-select" [(ngModel)]="mt.kind">
            @for (k of maintenanceKinds; track k) { <option [ngValue]="k">{{ maintenanceKindKey(k) | t }}</option> }
          </select></div>
        <div class="col-md-4"><label class="form-label" for="mt-date">{{ 'assets.performedOn' | t }}</label>
          <input id="mt-date" type="date" class="form-control" [max]="today" [(ngModel)]="mt.performedOn" /></div>
        <div class="col-md-4"><label class="form-label" for="mt-cost">{{ 'assets.cost' | t }}</label>
          <input id="mt-cost" class="form-control" inputmode="decimal" [(ngModel)]="mtCost" /></div>
      </div>
      <div class="row g-2 mb-2">
        <div class="col-md-8"><label class="form-label" for="mt-by">{{ 'assets.performedBy' | t }}</label>
          <input id="mt-by" class="form-control" maxlength="200" [(ngModel)]="mt.performedBy" /></div>
        <div class="col-md-4"><label class="form-label" for="mt-after">{{ 'assets.statusAfter' | t }}</label>
          <select id="mt-after" class="form-select" [(ngModel)]="mt.statusAfter">
            @for (k of [0, 1, 2]; track k) { <option [ngValue]="k">{{ equipmentStatusKey(k) | t }}</option> }
          </select></div>
      </div>
      <div class="mb-2">
        <label class="form-label" for="mt-desc">{{ 'assets.workDone' | t }} *</label>
        <textarea id="mt-desc" class="form-control" rows="2" maxlength="2000" [(ngModel)]="mt.description"></textarea>
      </div>
      <div class="row g-2 align-items-end">
        <div class="col-md-4"><label class="form-label" for="mt-next">{{ 'assets.nextService' | t }}</label>
          <input id="mt-next" type="date" class="form-control" [(ngModel)]="mt.nextDueOn" /></div>
        <div class="col-md-8 form-text">{{ 'assets.nextHint' | t }}</div>
      </div>
      @if (formError()) { <div class="alert alert-danger py-2 small mt-2 mb-0" role="alert">{{ formError() }}</div> }
      <div class="text-end mt-2"><button type="button" class="btn btn-primary btn-sm" [disabled]="busy()" (click)="saveMaintenance()">{{ 'common.save' | t }}</button></div>
    </div>
  }
  <h6>{{ 'assets.history' | t }}</h6>
  <ul class="list-group list-group-flush">
    @for (h of history(); track h.id) {
      <li class="list-group-item px-0">
        <div class="d-flex justify-content-between">
          <span class="fw-semibold">{{ maintenanceKindKey(h.kind) | t }} · {{ h.performedOn | date: 'dd.MM.yyyy' }}</span>
          <span class="pill s{{ h.statusAfter }}">{{ equipmentStatusKey(h.statusAfter) | t }}</span>
        </div>
        <div class="small">{{ h.description }}</div>
        <div class="small text-muted">
          {{ h.performedBy ?? '' }}@if (h.cost !== null && h.cost !== undefined) { · {{ h.cost | number: '1.2-2' }} € }
          @if (h.nextDueOn) { · {{ 'assets.nextService' | t }}: {{ h.nextDueOn | date: 'dd.MM.yyyy' }} }
          @if (h.recordedByName) { · {{ h.recordedByName }} }
        </div>
      </li>
    } @empty {
      <li class="list-group-item px-0 text-muted">{{ 'assets.noHistory' | t }}</li>
    }
  </ul>
</hms-drawer>
  `,
})
export class AssetsPage implements OnInit {
  private readonly api = inject(AssetsService);
  private readonly facilitiesApi = inject(FacilitiesService);
  private readonly departmentsApi = inject(DepartmentsService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);

  readonly today = todayIso();
  readonly roomKinds = Object.values(RoomKind).filter((v): v is RoomKind => typeof v === 'number');
  readonly roomStatuses = Object.values(RoomStatus).filter((v): v is RoomStatus => typeof v === 'number');
  readonly equipmentStatuses = Object.values(EquipmentStatus).filter((v): v is EquipmentStatus => typeof v === 'number');
  readonly maintenanceKinds = Object.values(MaintenanceKind).filter((v): v is MaintenanceKind => typeof v === 'number');

  readonly tab = signal<Tab>('equipment');
  readonly summary = signal<AssetsSummary | null>(null);
  readonly facilities = signal<FacilityDto[]>([]);
  readonly departments = signal<DepartmentDto[]>([]);
  readonly rooms = signal<Room[]>([]);
  private readonly allRooms = signal<Room[]>([]);
  readonly equipment = signal<Equipment[]>([]);
  readonly history = signal<MaintenanceRecord[]>([]);
  readonly selected = signal<Equipment | null>(null);

  readonly facilityId = signal<number | null>(null);
  readonly status = signal<EquipmentStatus | null>(null);
  readonly search = signal('');
  readonly dueDays = signal(30);
  readonly includeInactive = signal(false);

  readonly loading = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  readonly roomOpen = signal(false);
  readonly equipmentOpen = signal(false);
  readonly statusOpen = signal(false);
  readonly historyOpen = signal(false);

  readonly canManage = computed(() => this.summary()?.canManage ?? false);
  readonly dueCount = computed(() => {
    const s = this.summary();
    return s ? s.maintenanceOverdue + s.maintenanceDueSoon : 0;
  });

  room: RoomBody = this.blankRoom();
  eq: EquipmentBody = this.blankEquipment();
  eqInterval = '';
  st: StatusForm = { target: 'room', id: 0, name: '', status: 0, note: '' };
  mt: MaintenanceBody = this.blankMaintenance();
  mtCost = '';

  readonly isSet = (v: unknown) => !!v;

  ngOnInit(): void {
    forkJoin({
      f: this.facilitiesApi.getFacilities({ pageNumber: 1, pageSize: 1000, sortBy: 'name', sortDesc: false }),
      d: this.departmentsApi.getDepartments({ pageNumber: 1, pageSize: 1000, sortBy: 'name', sortDesc: false }),
    }).subscribe({
      next: ({ f, d }) => { this.facilities.set(f.items ?? []); this.departments.set(d.items ?? []); },
      error: () => { /* lists stay empty; the register still loads */ },
    });
    this.loadAllRooms();
    this.load();
  }

  setTab(t: Tab): void {
    this.tab.set(t);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.summary().subscribe({ next: (s) => this.summary.set(s), error: () => {} });
    const done = { complete: () => this.loading.set(false) };
    const fail = (e: unknown) => { this.loading.set(false); this.error.set(apiErrorMessage(e, this.i18n.t('assets.errors.load'))); };
    if (this.tab() === 'rooms') {
      this.api.rooms(this.facilityId(), this.includeInactive()).subscribe({ next: (r) => this.rooms.set(r), error: fail, ...done });
    } else {
      const due = this.tab() === 'due';
      this.api.equipment({
        facilityId: this.facilityId(),
        status: due ? null : this.status(),
        search: due ? null : this.search(),
        dueWithinDays: due ? this.dueDays() : null,
      }).subscribe({ next: (e) => this.equipment.set(e), error: fail, ...done });
    }
  }

  private loadAllRooms(): void {
    this.api.rooms(null, false).subscribe({ next: (r) => this.allRooms.set(r), error: () => {} });
  }

  departmentsOf(facilityId: number): DepartmentDto[] {
    return this.departments().filter((d) => d.facilityId === facilityId);
  }

  roomsOf(facilityId: number): Room[] {
    return this.allRooms().filter((r) => r.facilityId === facilityId);
  }

  roomKindKey(k: RoomKind): string { return `assets.roomKinds.${ROOM_KIND_KEYS[k]}`; }
  roomStatusKey(k: RoomStatus): string { return `assets.roomStatus.${ROOM_STATUS_KEYS[k]}`; }
  equipmentStatusKey(k: EquipmentStatus): string { return `assets.equipmentStatus.${EQUIPMENT_STATUS_KEYS[k]}`; }
  maintenanceKindKey(k: MaintenanceKind): string { return `assets.maintenanceKinds.${MAINTENANCE_KIND_KEYS[k]}`; }

  dueText(e: Equipment): string {
    const d = e.dueInDays ?? 0;
    if (d < 0) return this.i18n.t('assets.overdueBy').replace('{0}', String(-d));
    if (d === 0) return this.i18n.t('assets.dueToday');
    return this.i18n.t('assets.dueIn').replace('{0}', String(d));
  }

  // ───── rooms ─────

  private blankRoom(): RoomBody {
    return { id: null, facilityId: 0, departmentId: null, name: '', code: null, kind: RoomKind.Consultation, floor: null, note: null, isActive: true };
  }

  openRoom(r: Room | null): void {
    this.formError.set(null);
    this.room = r
      ? { id: r.id, facilityId: r.facilityId, departmentId: r.departmentId ?? null, name: r.name, code: r.code ?? null, kind: r.kind,
          floor: r.floor ?? null, note: r.note ?? null, isActive: r.isActive }
      : { ...this.blankRoom(), facilityId: this.facilityId() ?? this.facilities()[0]?.id ?? 0 };
    this.roomOpen.set(true);
  }

  saveRoom(): void {
    if (!this.room.facilityId) return this.formError.set(this.i18n.t('assets.errors.facility'));
    if (!text(this.room.name)) return this.formError.set(this.i18n.t('assets.errors.roomName'));
    const body: RoomBody = { ...this.room, name: this.room.name.trim(), code: text(this.room.code), floor: text(this.room.floor), note: text(this.room.note) };
    this.run(this.api.saveRoom(body), () => {
      this.roomOpen.set(false);
      this.feedback.success(this.i18n.t('common.saved'));
      this.loadAllRooms();
    });
  }

  // ───── equipment ─────

  private blankEquipment(): EquipmentBody {
    return { id: null, facilityId: 0, roomId: null, name: '', inventoryNumber: '', category: null, manufacturer: null, model: null, serialNumber: null,
      purchaseDate: null, warrantyUntil: null, maintenanceIntervalDays: null, nextMaintenanceDue: null, note: null };
  }

  openEquipment(e: Equipment | null): void {
    this.formError.set(null);
    this.eq = e
      ? { id: e.id, facilityId: e.facilityId, roomId: e.roomId ?? null, name: e.name, inventoryNumber: e.inventoryNumber, category: e.category ?? null,
          manufacturer: e.manufacturer ?? null, model: e.model ?? null, serialNumber: e.serialNumber ?? null, purchaseDate: e.purchaseDate ?? null,
          warrantyUntil: e.warrantyUntil ?? null, maintenanceIntervalDays: e.maintenanceIntervalDays ?? null,
          nextMaintenanceDue: e.nextMaintenanceDue ?? null, note: e.note ?? null }
      : { ...this.blankEquipment(), facilityId: this.facilityId() ?? this.facilities()[0]?.id ?? 0 };
    this.eqInterval = this.eq.maintenanceIntervalDays ? String(this.eq.maintenanceIntervalDays) : '';
    this.equipmentOpen.set(true);
  }

  saveEquipment(): void {
    const e = this.eq;
    if (!e.facilityId) return this.formError.set(this.i18n.t('assets.errors.facility'));
    if (!text(e.name) || !text(e.inventoryNumber)) return this.formError.set(this.i18n.t('assets.errors.nameInventory'));
    const interval = num(this.eqInterval);
    if (interval !== null && (!Number.isInteger(interval) || interval < 1 || interval > 3650)) return this.formError.set(this.i18n.t('assets.errors.interval'));
    if (e.purchaseDate && e.purchaseDate > this.today) return this.formError.set(this.i18n.t('assets.errors.purchaseFuture'));
    if (e.purchaseDate && e.warrantyUntil && e.warrantyUntil < e.purchaseDate) return this.formError.set(this.i18n.t('assets.errors.warranty'));
    const body: EquipmentBody = {
      ...e, name: e.name.trim(), inventoryNumber: e.inventoryNumber.trim(), category: text(e.category), manufacturer: text(e.manufacturer),
      model: text(e.model), serialNumber: text(e.serialNumber), note: text(e.note), maintenanceIntervalDays: interval,
      purchaseDate: e.purchaseDate || null, warrantyUntil: e.warrantyUntil || null, nextMaintenanceDue: e.nextMaintenanceDue || null,
    };
    this.run(this.api.saveEquipment(body), () => {
      this.equipmentOpen.set(false);
      this.feedback.success(this.i18n.t('common.saved'));
    });
  }

  // ───── status ─────

  openStatus(target: 'room' | 'equipment', id: number, name: string, status: number): void {
    this.formError.set(null);
    const fallback = target === 'equipment' && !this.canManage() ? EquipmentStatus.OutOfOrder : status;
    this.st = { target, id, name, status: fallback, note: '' };
    this.statusOpen.set(true);
  }

  saveStatus(): void {
    const s = this.st;
    const needsNote = s.target === 'room' ? s.status >= RoomStatus.Maintenance : s.status !== EquipmentStatus.InService;
    if (needsNote && !text(s.note)) return this.formError.set(this.i18n.t('assets.errors.reason'));
    const go = () => this.run(
      s.target === 'room' ? this.api.setRoomStatus(s.id, s.status, text(s.note)) : this.api.setEquipmentStatus(s.id, s.status, text(s.note)),
      () => { this.statusOpen.set(false); this.feedback.success(this.i18n.t('common.saved')); });
    if (s.target === 'equipment' && s.status === EquipmentStatus.Retired) {
      this.feedback.confirm({ title: this.i18n.t('assets.retireTitle'), message: this.i18n.t('assets.retireWarning'),
        confirmText: this.i18n.t('assets.retire'), danger: true }).then((ok) => { if (ok) go(); });
    } else {
      go();
    }
  }

  // ───── maintenance ─────

  private blankMaintenance(): MaintenanceBody {
    return { kind: MaintenanceKind.Preventive, performedOn: todayIso(), performedBy: null, cost: null, description: '', statusAfter: EquipmentStatus.InService, nextDueOn: null };
  }

  openHistory(e: Equipment): void {
    this.selected.set(e);
    this.formError.set(null);
    this.mt = this.blankMaintenance();
    this.mtCost = '';
    this.history.set([]);
    this.historyOpen.set(true);
    this.api.history(e.id).subscribe({ next: (h) => this.history.set(h), error: (err) => this.formError.set(apiErrorMessage(err, this.i18n.t('assets.errors.load'))) });
  }

  saveMaintenance(): void {
    const e = this.selected();
    if (!e) return;
    const m = this.mt;
    if (!m.performedOn || m.performedOn > this.today) return this.formError.set(this.i18n.t('assets.errors.performedOn'));
    if (!text(m.description)) return this.formError.set(this.i18n.t('assets.errors.description'));
    const cost = num(this.mtCost);
    if (cost !== null && (!Number.isFinite(cost) || cost < 0)) return this.formError.set(this.i18n.t('assets.errors.cost'));
    if (m.nextDueOn && m.nextDueOn <= m.performedOn) return this.formError.set(this.i18n.t('assets.errors.nextDue'));
    const body: MaintenanceBody = { ...m, performedBy: text(m.performedBy), description: m.description.trim(), cost, nextDueOn: m.nextDueOn || null };
    this.run(this.api.recordMaintenance(e.id, body), () => {
      this.feedback.success(this.i18n.t('assets.serviceSaved'));
      this.openHistory({ ...e, status: body.statusAfter });
    });
  }

  private run<T>(obs: import('rxjs').Observable<T>, ok: () => void): void {
    this.busy.set(true);
    this.formError.set(null);
    obs.subscribe({
      next: () => { this.busy.set(false); ok(); this.load(); },
      error: (err) => { this.busy.set(false); this.formError.set(apiErrorMessage(err, this.i18n.t('common.error'))); },
    });
  }
}
