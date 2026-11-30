import { Directive, ElementRef, OnDestroy, OnInit, inject, signal } from '@angular/core';

/** Base for charts drawn in pixel space: tracks the host element's width with a ResizeObserver. */
@Directive()
export abstract class ResizeHost implements OnInit, OnDestroy {
  protected readonly host = inject(ElementRef<HTMLElement>);
  readonly width = signal(600);
  private observer?: ResizeObserver;

  ngOnInit(): void {
    const el = this.host.nativeElement as HTMLElement;
    this.width.set(Math.max(200, el.clientWidth || 600));
    this.observer = new ResizeObserver((entries) => {
      const w = Math.round(entries[0]?.contentRect.width ?? 0);
      if (w > 0 && w !== this.width()) this.width.set(Math.max(200, w));
    });
    this.observer.observe(el);
  }

  ngOnDestroy(): void {
    this.observer?.disconnect();
  }
}
