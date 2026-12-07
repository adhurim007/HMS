import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Initials of a person in a circle. The tint is the same for the same name everywhere. <hms-avatar [name]="p.fullName" /> */
@Component({
  selector: 'hms-avatar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="hms-avatar" [class.hms-avatar--lg]="size() === 'lg'" [attr.data-tone]="tone()" aria-hidden="true">{{ initials() }}</span>`,
})
export class AvatarComponent {
  readonly name = input<string | null | undefined>('');
  readonly size = input<'md' | 'lg'>('md');

  protected readonly initials = computed(() => {
    const words = (this.name() ?? '').replace(/^Dr\.?\s+/i, '').trim().split(/\s+/).filter(Boolean);
    return ((words[0]?.[0] ?? '?') + (words.length > 1 ? words[words.length - 1][0] : '')).toUpperCase();
  });
  protected readonly tone = computed(() => [...(this.name() ?? '')].reduce((n, c) => n + c.charCodeAt(0), 0) % 4);
}
