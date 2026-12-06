import { ChangeDetectionStrategy, Component, ElementRef, OnDestroy, inject, input, output, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TranslatePipe } from '../core/i18n/translate.pipe';
import { I18nService } from '../core/i18n/i18n.service';

/** The browser's BarcodeDetector (Chrome/Edge on Android, Chrome on macOS, …); not in TypeScript's DOM types yet. */
interface DetectedBarcode {
  rawValue: string;
}
interface BarcodeDetectorLike {
  detect(source: CanvasImageSource): Promise<DetectedBarcode[]>;
}
type BarcodeDetectorCtor = new (options?: { formats?: string[] }) => BarcodeDetectorLike;

const FORMATS = ['ean_13', 'ean_8', 'upc_a', 'upc_e', 'code_128', 'code_39', 'qr_code', 'data_matrix', 'itf'];

/**
 * A field for scanned codes. Hand scanners type the code and press Enter, so the field emits on Enter.
 * Where the browser can read barcodes from the camera (phones), a camera button scans with it.
 */
@Component({
  selector: 'hms-barcode-scan',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, TranslatePipe],
  template: `
    <div class="input-group" [class.input-group-sm]="small()">
      <span class="input-group-text"><i class="ri-barcode-line" aria-hidden="true"></i></span>
      <input #field class="form-control" [placeholder]="placeholder() || ('barcode.placeholder' | t)" [attr.aria-label]="'barcode.label' | t"
             autocomplete="off" maxlength="64" [(ngModel)]="code" (keydown.enter)="submit($event)" />
      @if (cameraSupported) {
        <button type="button" class="btn btn-outline-secondary" (click)="toggleCamera()" [attr.aria-pressed]="scanning()"
                [title]="'barcode.camera' | t">
          <i [class]="scanning() ? 'ri-close-line' : 'ri-camera-line'" aria-hidden="true"></i>
          <span class="visually-hidden">{{ 'barcode.camera' | t }}</span>
        </button>
      }
    </div>
    @if (scanning()) {
      <div class="mt-2 position-relative border rounded overflow-hidden bg-dark" style="max-width: 22rem">
        <video #video class="w-100 d-block" muted playsinline></video>
        <div class="position-absolute top-50 start-0 end-0 border-top border-danger opacity-75" aria-hidden="true"></div>
      </div>
      <div class="small text-muted mt-1">{{ 'barcode.aim' | t }}</div>
    }
    @if (cameraError()) { <div class="small text-danger mt-1" role="alert">{{ cameraError() }}</div> }
  `,
})
export class BarcodeScanComponent implements OnDestroy {
  private readonly i18n = inject(I18nService);

  readonly placeholder = input<string>('');
  readonly small = input(false);
  readonly scanned = output<string>();

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
  private readonly video = viewChild<ElementRef<HTMLVideoElement>>('video');

  readonly cameraSupported = typeof window !== 'undefined' && 'BarcodeDetector' in window && !!navigator.mediaDevices?.getUserMedia;
  readonly scanning = signal(false);
  readonly cameraError = signal('');
  code = '';

  private stream: MediaStream | null = null;
  private timer: ReturnType<typeof setTimeout> | null = null;

  submit(event?: Event): void {
    event?.preventDefault();
    const value = this.code.trim();
    if (!value) return;
    this.code = '';
    this.scanned.emit(value);
  }

  focus(): void {
    this.field()?.nativeElement.focus();
  }

  async toggleCamera(): Promise<void> {
    if (this.scanning()) {
      this.stop();
      return;
    }
    this.cameraError.set('');
    try {
      this.stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
    } catch {
      this.cameraError.set(this.i18n.t('barcode.noCamera'));
      return;
    }
    this.scanning.set(true);
    // Wait for the <video> to render.
    setTimeout(() => this.startDetecting(), 0);
  }

  private async startDetecting(): Promise<void> {
    const el = this.video()?.nativeElement;
    if (!el || !this.stream) return this.stop();
    el.srcObject = this.stream;
    await el.play().catch(() => undefined);
    const Detector = (window as unknown as { BarcodeDetector: BarcodeDetectorCtor }).BarcodeDetector;
    const detector = new Detector({ formats: FORMATS });
    const tick = async () => {
      if (!this.scanning()) return;
      try {
        const found = await detector.detect(el);
        const value = found[0]?.rawValue?.trim();
        if (value) {
          this.stop();
          this.scanned.emit(value);
          return;
        }
      } catch {
        // A frame that cannot be read yet; keep trying.
      }
      this.timer = setTimeout(tick, 250);
    };
    tick();
  }

  stop(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
    this.stream?.getTracks().forEach((t) => t.stop());
    this.stream = null;
    this.scanning.set(false);
  }

  ngOnDestroy(): void {
    this.stop();
  }
}
