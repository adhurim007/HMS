import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { PortalDoctor, PortalService, PortalThread, PortalThreadCategory, PortalThreadDetail, PortalThreadStatus, THREAD_CATEGORIES } from './portal.api';
import { apiErrorMessage } from '../../core/utils/api-error';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Secure messages between the patient and the clinic. The e-mail notice only says a message is waiting. */
@Component({
  selector: 'app-portal-messages',
  imports: [CommonModule, FormsModule, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .thread { cursor: pointer; }
    .thread.active { background: var(--vz-primary-bg-subtle, rgba(64,81,137,.08)); }
    .bubble { max-width: 85%; white-space: pre-wrap; border-radius: .75rem; padding: .5rem .75rem; }
    .mine { background: var(--vz-primary); color: #fff; margin-left: auto; }
    .theirs { background: var(--vz-secondary-bg); border: 1px solid var(--vz-border-color); }
  `],
  template: `
<div class="d-flex align-items-center mb-3 gap-2 flex-wrap">
  <h3 class="mb-0 flex-grow-1">{{ 'portalMsg.title' | t }}</h3>
  <button type="button" class="btn btn-primary btn-sm" (click)="startNew()"><i class="ri-add-line me-1" aria-hidden="true"></i>{{ 'portalMsg.new' | t }}</button>
</div>
<p class="text-muted small">{{ 'portalMsg.hint' | t }}</p>
<div class="alert alert-danger" role="alert" *ngIf="error()">{{ error() }}</div>

<div class="row g-3">
  <div class="col-md-5">
    <div class="card mb-0">
      <ul class="list-group list-group-flush">
        <li class="list-group-item text-muted" *ngIf="threads().length === 0">{{ 'portalMsg.none' | t }}</li>
        <li *ngFor="let t of threads()" class="list-group-item thread" [class.active]="current()?.thread?.id === t.id"
            (click)="open(t.id)" (keydown.enter)="open(t.id)" tabindex="0" role="button">
          <div class="d-flex gap-2 align-items-center">
            <span class="fw-semibold flex-grow-1 text-truncate" [class.text-primary]="t.unread">{{ t.subject }}</span>
            <span class="badge bg-primary" *ngIf="t.unread">{{ 'portalMsg.newBadge' | t }}</span>
            <span class="badge bg-secondary-subtle text-secondary" *ngIf="t.status === Status.Closed">{{ 'portalMsg.closed' | t }}</span>
          </div>
          <div class="small text-muted text-truncate">{{ t.lastMessagePreview }}</div>
          <div class="small text-muted">{{ t.lastMessageAt | date: 'dd.MM.yyyy HH:mm' }} · {{ ('portalMsg.cat.' + cat(t.category)) | t }}<span *ngIf="t.doctorName"> · {{ t.doctorName }}</span></div>
        </li>
      </ul>
    </div>
  </div>

  <div class="col-md-7">
    <!-- New conversation -->
    <div class="card" *ngIf="composing()">
      <div class="card-header"><h5 class="card-title mb-0">{{ 'portalMsg.new' | t }}</h5></div>
      <div class="card-body">
        <div class="row g-2">
          <div class="col-sm-6">
            <label class="form-label" for="pm-cat">{{ 'portalMsg.category' | t }}</label>
            <select id="pm-cat" class="form-select" [(ngModel)]="category">
              <option *ngFor="let c of categories; let i = index" [ngValue]="i">{{ ('portalMsg.cat.' + c) | t }}</option>
            </select>
          </div>
          <div class="col-sm-6">
            <label class="form-label" for="pm-doc">{{ 'portalMsg.doctor' | t }}</label>
            <select id="pm-doc" class="form-select" [(ngModel)]="doctorId">
              <option [ngValue]="null">{{ 'portalMsg.anyDoctor' | t }}</option>
              <option *ngFor="let d of doctors()" [ngValue]="d.id">{{ d.fullName }}<ng-container *ngIf="d.specialty"> · {{ d.specialty }}</ng-container></option>
            </select>
          </div>
          <div class="col-12">
            <label class="form-label" for="pm-subj">{{ 'portalMsg.subject' | t }}</label>
            <input id="pm-subj" class="form-control" maxlength="200" [(ngModel)]="subject" />
          </div>
          <div class="col-12">
            <label class="form-label" for="pm-body">{{ 'portalMsg.message' | t }}</label>
            <textarea id="pm-body" class="form-control" rows="5" maxlength="4000" [(ngModel)]="body"></textarea>
          </div>
        </div>
        <div class="alert alert-warning small mt-3 mb-0">{{ 'portalMsg.urgent' | t }}</div>
      </div>
      <div class="card-footer d-flex justify-content-end gap-2">
        <button type="button" class="btn btn-light" (click)="composing.set(false)">{{ 'common.cancel' | t }}</button>
        <button type="button" class="btn btn-primary" [disabled]="busy() || !subject.trim() || !body.trim()" (click)="send()">
          <i class="ri-send-plane-line me-1" aria-hidden="true"></i>{{ 'portalMsg.send' | t }}
        </button>
      </div>
    </div>

    <!-- Conversation -->
    <div class="card" *ngIf="!composing() && current() as c">
      <div class="card-header">
        <h5 class="card-title mb-0">{{ c.thread.subject }}</h5>
        <div class="small text-muted">{{ ('portalMsg.cat.' + cat(c.thread.category)) | t }}<span *ngIf="c.thread.doctorName"> · {{ c.thread.doctorName }}</span></div>
      </div>
      <div class="card-body d-flex flex-column gap-2">
        <div *ngFor="let m of c.messages" class="bubble" [class.mine]="m.fromPatient" [class.theirs]="!m.fromPatient">
          <div class="small opacity-75 mb-1">{{ m.authorName }} · {{ m.sentAt | date: 'dd.MM.yyyy HH:mm' }}</div>{{ m.body }}
        </div>
        <div class="small text-muted text-center" *ngIf="c.thread.status === Status.Closed">{{ 'portalMsg.closedHint' | t }}</div>
      </div>
      <div class="card-footer">
        <label class="visually-hidden" for="pm-reply">{{ 'portalMsg.reply' | t }}</label>
        <textarea id="pm-reply" class="form-control mb-2" rows="3" maxlength="4000" [(ngModel)]="replyText" [placeholder]="'portalMsg.reply' | t"></textarea>
        <div class="d-flex justify-content-end">
          <button type="button" class="btn btn-primary btn-sm" [disabled]="busy() || !replyText.trim()" (click)="reply(c.thread.id)">
            <i class="ri-send-plane-line me-1" aria-hidden="true"></i>{{ 'portalMsg.send' | t }}
          </button>
        </div>
      </div>
    </div>

    <div class="text-muted text-center py-5" *ngIf="!composing() && !current() && threads().length > 0">{{ 'portalMsg.pick' | t }}</div>
  </div>
</div>
  `,
})
export class PortalMessagesPage implements OnInit {
  private readonly portal = inject(PortalService);
  private readonly route = inject(ActivatedRoute);

  readonly threads = signal<PortalThread[]>([]);
  readonly current = signal<PortalThreadDetail | null>(null);
  readonly doctors = signal<PortalDoctor[]>([]);
  readonly composing = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly categories = THREAD_CATEGORIES;
  readonly Status = PortalThreadStatus;
  readonly cat = (i: number) => THREAD_CATEGORIES[i] ?? 'General';

  category: PortalThreadCategory = 0;
  doctorId: number | null = null;
  subject = '';
  body = '';
  replyText = '';

  ngOnInit(): void {
    const id = Number(this.route.snapshot.queryParamMap.get('id'));
    this.load(id > 0 ? id : null);
  }

  private load(openId: number | null): void {
    this.portal.threads().subscribe({
      next: (list) => {
        this.threads.set(list);
        if (openId) this.open(openId);
      },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  open(id: number): void {
    this.composing.set(false);
    this.error.set(null);
    this.portal.thread(id).subscribe({
      next: (d) => {
        this.current.set(d);
        this.threads.update((list) => list.map((t) => (t.id === id ? { ...t, unread: false } : t)));
      },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  startNew(): void {
    this.composing.set(true);
    this.current.set(null);
    this.subject = '';
    this.body = '';
    if (this.doctors().length === 0) this.portal.doctors().subscribe({ next: (d) => this.doctors.set(d), error: () => {} });
  }

  send(): void {
    this.busy.set(true);
    this.error.set(null);
    this.portal.startThread({ category: this.category, subject: this.subject.trim(), body: this.body.trim(), doctorId: this.doctorId }).subscribe({
      next: (id) => { this.busy.set(false); this.composing.set(false); this.load(id); },
      error: (e) => { this.busy.set(false); this.error.set(apiErrorMessage(e)); },
    });
  }

  reply(id: number): void {
    this.busy.set(true);
    this.error.set(null);
    this.portal.reply(id, this.replyText.trim()).subscribe({
      next: (m) => {
        this.busy.set(false);
        this.replyText = '';
        this.current.update((c) => (c ? { thread: { ...c.thread, status: PortalThreadStatus.Open }, messages: [...c.messages, m] } : c));
        this.load(null);
      },
      error: (e) => { this.busy.set(false); this.error.set(apiErrorMessage(e)); },
    });
  }
}
