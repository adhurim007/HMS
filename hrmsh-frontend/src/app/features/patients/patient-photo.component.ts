import { ChangeDetectionStrategy, Component, ElementRef, OnDestroy, OnInit, inject, input, signal, viewChild } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { I18nService } from '../../core/i18n/i18n.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { PdfService } from '../../core/services/pdf.service';
import { DrawerComponent, FeedbackService } from '../../shared/ui';

const MAX_SIDE = 600;

/** Draws an image (or a video frame) scaled to at most 600 px on the long side and returns a JPEG. */
function toJpeg(source: CanvasImageSource, width: number, height: number): Promise<Blob> {
  const scale = Math.min(1, MAX_SIDE / Math.max(width, height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(width * scale);
  canvas.height = Math.round(height * scale);
  canvas.getContext('2d')!.drawImage(source, 0, 0, canvas.width, canvas.height);
  return new Promise((resolve, reject) => canvas.toBlob((b) => (b ? resolve(b) : reject(new Error('encode'))), 'image/jpeg', 0.85));
}

/** Patient photo (upload or webcam) and the printable patient card with a QR code of the record number. */
@Component({
  selector: 'app-patient-photo',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslatePipe, DrawerComponent],
  styles: [`
    .photo { width: 96px; height: 120px; object-fit: cover; border-radius: .5rem; border: 1px solid var(--bs-border-color); }
    .empty { width: 96px; height: 120px; border-radius: .5rem; border: 1px dashed var(--bs-border-color); display: flex; align-items: center; justify-content: center; color: var(--bs-secondary-color); font-size: 2rem; }
    video { width: 100%; border-radius: .5rem; background: #000; }
  `],
  template: `
<div class="d-flex gap-3 align-items-start mb-3">
  @if (url()) { <img [src]="url()" class="photo" [alt]="'photo.alt' | t" /> }
  @else { <div class="empty" aria-hidden="true"><i class="ri-user-3-line"></i></div> }
  <div class="d-flex flex-column gap-1">
    <input #file type="file" accept="image/png,image/jpeg,image/webp" class="d-none" (change)="onFile($event)" />
    <button type="button" class="btn btn-sm btn-light text-start" [disabled]="busy()" (click)="file.click()"><i class="ri-upload-2-line me-1" aria-hidden="true"></i>{{ 'photo.upload' | t }}</button>
    <button type="button" class="btn btn-sm btn-light text-start" [disabled]="busy()" (click)="openCamera()"><i class="ri-camera-line me-1" aria-hidden="true"></i>{{ 'photo.camera' | t }}</button>
    @if (url()) { <button type="button" class="btn btn-sm btn-link text-danger text-start p-0" [disabled]="busy()" (click)="remove()">{{ 'photo.remove' | t }}</button> }
    <button type="button" class="btn btn-sm btn-soft-primary text-start" (click)="printCard()"><i class="ri-bank-card-line me-1" aria-hidden="true"></i>{{ 'photo.printCard' | t }}</button>
  </div>
</div>

<hms-drawer [open]="cameraOpen()" [title]="'photo.camera' | t" (closed)="closeCamera()">
  @if (cameraError()) { <div class="alert alert-warning small">{{ cameraError() }}</div> }
  <video #video autoplay playsinline muted></video>
  <div drawer-footer class="d-flex justify-content-end gap-2">
    <button type="button" class="btn btn-light" (click)="closeCamera()">{{ 'common.cancel' | t }}</button>
    <button type="button" class="btn btn-primary" [disabled]="busy() || !!cameraError()" (click)="capture()"><i class="ri-camera-fill me-1" aria-hidden="true"></i>{{ 'photo.take' | t }}</button>
  </div>
</hms-drawer>
  `,
})
export class PatientPhotoComponent implements OnInit, OnDestroy {
  readonly patientId = input.required<number>();

  private readonly http = inject(HttpClient);
  private readonly pdf = inject(PdfService);
  private readonly feedback = inject(FeedbackService);
  private readonly i18n = inject(I18nService);
  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');

  readonly url = signal<string | null>(null);
  readonly busy = signal(false);
  readonly cameraOpen = signal(false);
  readonly cameraError = signal<string | null>(null);
  private stream: MediaStream | null = null;

  private get base(): string {
    return `${environment.apiUrl}/patients/${this.patientId()}`;
  }

  ngOnInit(): void {
    this.load();
  }

  ngOnDestroy(): void {
    this.stopStream();
    this.setUrl(null);
  }

  private load(): void {
    this.http.get(`${this.base}/photo`, { responseType: 'blob', observe: 'response' }).subscribe({
      next: (r) => this.setUrl(r.status === 200 && r.body && r.body.size > 0 ? URL.createObjectURL(r.body) : null),
      error: () => this.setUrl(null),
    });
  }

  private setUrl(url: string | null): void {
    const old = this.url();
    if (old) URL.revokeObjectURL(old);
    this.url.set(url);
  }

  onFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (!/^image\/(png|jpeg|webp)$/.test(file.type)) {
      this.feedback.warning(this.i18n.t('photo.errors.type'));
      return;
    }
    const img = new Image();
    const src = URL.createObjectURL(file);
    img.onload = () => {
      URL.revokeObjectURL(src);
      toJpeg(img, img.naturalWidth, img.naturalHeight).then((b) => this.upload(b), () => this.feedback.error(this.i18n.t('photo.errors.read')));
    };
    img.onerror = () => { URL.revokeObjectURL(src); this.feedback.error(this.i18n.t('photo.errors.read')); };
    img.src = src;
  }

  async openCamera(): Promise<void> {
    this.cameraError.set(null);
    this.cameraOpen.set(true);
    if (!navigator.mediaDevices?.getUserMedia) {
      this.cameraError.set(this.i18n.t('photo.errors.noCamera'));
      return;
    }
    try {
      this.stream = await navigator.mediaDevices.getUserMedia({ video: { width: { ideal: 1280 }, height: { ideal: 720 } }, audio: false });
      const v = this.video()?.nativeElement;
      if (v) v.srcObject = this.stream;
    } catch {
      this.cameraError.set(this.i18n.t('photo.errors.cameraDenied'));
    }
  }

  capture(): void {
    const v = this.video()?.nativeElement;
    if (!v || !v.videoWidth) return;
    toJpeg(v, v.videoWidth, v.videoHeight).then((b) => { this.closeCamera(); this.upload(b); }, () => this.feedback.error(this.i18n.t('photo.errors.read')));
  }

  closeCamera(): void {
    this.stopStream();
    this.cameraOpen.set(false);
  }

  private stopStream(): void {
    this.stream?.getTracks().forEach((t) => t.stop());
    this.stream = null;
  }

  private upload(blob: Blob): void {
    const form = new FormData();
    form.append('file', blob, 'photo.jpg');
    this.busy.set(true);
    this.http.post(`${this.base}/photo`, form).subscribe({
      next: () => { this.busy.set(false); this.feedback.success(this.i18n.t('photo.saved')); this.load(); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e, this.i18n.t('photo.errors.save'))); },
    });
  }

  async remove(): Promise<void> {
    const ok = await this.feedback.confirm({ title: this.i18n.t('photo.removeTitle'), confirmText: this.i18n.t('photo.remove'), danger: true });
    if (!ok) return;
    this.busy.set(true);
    this.http.delete(`${this.base}/photo`).subscribe({
      next: () => { this.busy.set(false); this.setUrl(null); },
      error: (e) => { this.busy.set(false); this.feedback.error(apiErrorMessage(e, this.i18n.t('common.error'))); },
    });
  }

  printCard(): void {
    this.pdf.open(`patients/${this.patientId()}/card`).subscribe({
      error: (e) => this.feedback.error(apiErrorMessage(e, this.i18n.t('photo.errors.card'))),
    });
  }
}
