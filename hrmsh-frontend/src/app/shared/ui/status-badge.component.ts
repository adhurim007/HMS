import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

export type Tone = 'success' | 'warning' | 'danger' | 'info' | 'neutral' | 'primary';

/**
 * Pill-shaped status label. Colour comes from the tone; text is always shown,
 * so the status never depends on colour alone.
 *
 * <hms-status-badge tone="warning">Në pritje</hms-status-badge>
 * <hms-status-badge [tone]="toneFor(a.status)" dot>{{ a.status }}</hms-status-badge>
 */
@Component({
    selector: 'hms-status-badge',
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `<span [class]="classes()">@if (dot()) {<span class="hms-badge-dot" aria-hidden="true"></span>}<ng-content /></span>`
})
export class StatusBadgeComponent {
  readonly tone = input<Tone>('neutral');
  readonly dot = input(false, { transform: (v: boolean | string) => v === '' || v === true || v === 'true' });

  protected readonly classes = computed(() => `hms-badge hms-badge--${this.tone()}`);
}

/** Maps the system's common status words (EN/SQ) to a tone, so lists stay consistent. */
export function toneForStatus(status: string | null | undefined): Tone {
  const s = (status ?? '').toLowerCase();
  if (/(complete|done|paid|valid|active|kryer|paguar|aktiv|validuar|confirmed|konfirmuar)/.test(s)) return 'success';
  if (/(pending|wait|draft|partial|pritje|draft|pjesërisht|scheduled|booked)/.test(s)) return 'warning';
  if (/(cancel|overdue|late|critical|fail|reject|no.?show|anul|vonuar|kritik|refuz)/.test(s)) return 'danger';
  if (/(progress|admitted|in.?visit|ongoing|shtruar|vazhdim)/.test(s)) return 'info';
  return 'neutral';
}
