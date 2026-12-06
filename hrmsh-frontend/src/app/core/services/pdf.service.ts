import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

/**
 * Downloads a PDF from the API (with the auth header added by the interceptor) and opens it
 * in a new tab, where it can be printed or saved.
 */
@Injectable({ providedIn: 'root' })
export class PdfService {
  private readonly http = inject(HttpClient);

  open(path: string): Observable<Blob> {
    // Open the tab synchronously (inside the click) so pop-up blockers allow it.
    const tab = window.open('', '_blank');
    return this.http
      .get(`${environment.apiUrl}/${path.replace(/^\//, '')}`, { responseType: 'blob' })
      .pipe(
        tap({
          next: (blob) => {
            const url = URL.createObjectURL(blob);
            if (tab) {
              tab.location.href = url;
            } else {
              window.open(url, '_blank');
            }
            setTimeout(() => URL.revokeObjectURL(url), 60_000);
          },
          error: () => tab?.close(),
        }),
      );
  }

  invoice(invoiceId: number): Observable<Blob> {
    return this.open(`Invoices/${invoiceId}/pdf`);
  }

  labReport(orderId: number): Observable<Blob> {
    return this.open(`Laboratory/orders/${orderId}/report`);
  }

  /** 50 × 30 mm barcode labels for the order's tubes (or one tube). */
  sampleLabels(orderId: number, sampleId?: number): Observable<Blob> {
    return this.open(`Laboratory/orders/${orderId}/labels${sampleId ? `?sampleId=${sampleId}` : ''}`);
  }

  dischargeLetter(admissionId: number): Observable<Blob> {
    return this.open(`inpatient/admissions/${admissionId}/discharge-letter`);
  }

  receipt(paymentId: number): Observable<Blob> {
    return this.open(`Payments/${paymentId}/receipt`);
  }
}
