import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { interval, startWith, switchMap, catchError, of } from 'rxjs';
import { QueueService } from './queue.service';
import { QueueDisplayDto } from './queue.api';

/**
 * Full-screen waiting-room display for a TV. Shows only ticket numbers and rooms (never patient names),
 * polls every 4 s, and announces new calls with a chime and speech synthesis.
 * Query params: departmentId, lang (sq | en, default sq).
 */
@Component({
  selector: 'app-queue-display-page',
  standalone: true,
  imports: [CommonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="qd" (click)="enableSound()">
      <header class="qd-head">
        <div class="qd-title">{{ lang === 'sq' ? 'Radha e pritjes' : 'Waiting room' }}</div>
        <div class="qd-clock">{{ now() | date: 'HH:mm' }}</div>
      </header>

      <main class="qd-main">
        <section class="qd-current">
          @if (data()?.calls?.[0]; as first) {
            <div class="qd-label">{{ lang === 'sq' ? 'Numri' : 'Number' }}</div>
            <div class="qd-code" [class.flash]="flash()">{{ first.code }}</div>
            @if (first.room) {
              <div class="qd-room">{{ lang === 'sq' ? 'Dhoma' : 'Room' }} {{ first.room }}</div>
            }
            @if (first.departmentName) {
              <div class="qd-dept">{{ first.departmentName }}</div>
            }
          } @else {
            <div class="qd-idle">{{ lang === 'sq' ? 'Ju lutem prisni të thirreni' : 'Please wait to be called' }}</div>
          }
        </section>

        <aside class="qd-side">
          <h3>{{ lang === 'sq' ? 'Thirrjet e fundit' : 'Recent calls' }}</h3>
          @for (c of (data()?.calls ?? []).slice(1); track c.ticketId) {
            <div class="qd-row"><span class="code">{{ c.code }}</span><span>{{ c.room ? (lang === 'sq' ? 'Dhoma ' : 'Room ') + c.room : '' }}</span></div>
          }
          <h3 class="mt">{{ lang === 'sq' ? 'Në vijim' : 'Next' }}</h3>
          <div class="qd-next">
            @for (n of data()?.nextUp ?? []; track n) {
              <span>{{ n }}</span>
            }
          </div>
          <div class="qd-count">{{ data()?.waitingCount ?? 0 }} {{ lang === 'sq' ? 'në pritje' : 'waiting' }}</div>
        </aside>
      </main>

      @if (!soundEnabled()) {
        <div class="qd-hint">{{ lang === 'sq' ? 'Kliko ekranin për të aktivizuar zërin' : 'Click the screen to enable sound' }}</div>
      }
    </div>
  `,
  styles: [
    `
      :host { position: fixed; inset: 0; z-index: 2000; }
      .qd { height: 100vh; display: flex; flex-direction: column; background: #0f1d40; color: #fff; font-family: inherit; cursor: default; }
      .qd-head { display: flex; justify-content: space-between; align-items: center; padding: 2vh 3vw; background: #405189; }
      .qd-title { font-size: 3.2vh; font-weight: 600; letter-spacing: 0.05em; }
      .qd-clock { font-size: 4vh; font-weight: 700; }
      .qd-main { flex: 1; display: grid; grid-template-columns: 2fr 1fr; gap: 2vw; padding: 3vh 3vw; min-height: 0; }
      .qd-current { display: flex; flex-direction: column; align-items: center; justify-content: center; background: rgba(255,255,255,0.06); border-radius: 2vh; }
      .qd-label { font-size: 4vh; opacity: 0.75; text-transform: uppercase; letter-spacing: 0.1em; }
      .qd-code { font-size: 24vh; font-weight: 800; line-height: 1; margin: 2vh 0; }
      .qd-code.flash { animation: flash 1s ease-in-out 3; }
      .qd-room { font-size: 8vh; font-weight: 700; color: #ffd166; }
      .qd-dept { font-size: 3.5vh; opacity: 0.8; margin-top: 1vh; }
      .qd-idle { font-size: 5vh; opacity: 0.7; }
      .qd-side { background: rgba(255,255,255,0.06); border-radius: 2vh; padding: 3vh 2vw; overflow: hidden; }
      .qd-side h3 { font-size: 3vh; color: #9fb3ff; margin: 0 0 1.5vh; text-transform: uppercase; }
      .qd-side h3.mt { margin-top: 4vh; }
      .qd-row { display: flex; justify-content: space-between; font-size: 4vh; padding: 0.8vh 0; border-bottom: 1px solid rgba(255,255,255,0.1); }
      .qd-row .code { font-weight: 700; }
      .qd-next { display: flex; flex-wrap: wrap; gap: 1vh 1.5vw; font-size: 3.5vh; }
      .qd-next span { background: rgba(255,255,255,0.12); padding: 0.5vh 1vw; border-radius: 1vh; }
      .qd-count { margin-top: 3vh; font-size: 3vh; opacity: 0.8; }
      .qd-hint { position: absolute; bottom: 1.5vh; left: 0; right: 0; text-align: center; opacity: 0.6; font-size: 2vh; }
      @keyframes flash { 0%, 100% { color: #fff; } 50% { color: #ffd166; transform: scale(1.04); } }
    `,
  ],
})
export class QueueDisplayPage implements OnInit {
  private readonly queue = inject(QueueService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  readonly data = signal<QueueDisplayDto | null>(null);
  readonly now = signal(new Date());
  readonly flash = signal(false);
  readonly soundEnabled = signal(false);

  lang: 'sq' | 'en' = 'sq';
  private departmentId: number | null = null;
  /** ticketId:callCount of the newest call already announced. */
  private lastAnnounced: string | null = null;
  private audio: AudioContext | null = null;

  ngOnInit(): void {
    const qp = this.route.snapshot.queryParamMap;
    this.lang = qp.get('lang') === 'en' ? 'en' : 'sq';
    this.departmentId = Number(qp.get('departmentId')) || null;

    interval(1000).pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.now.set(new Date()));

    interval(4000)
      .pipe(
        startWith(0),
        switchMap(() => this.queue.display(this.departmentId).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((d) => {
        if (!d) return;
        const first = d.calls[0];
        const key = first ? `${first.ticketId}:${first.callCount}` : null;
        if (key && this.lastAnnounced !== null && key !== this.lastAnnounced) {
          this.announce(first.code, first.room ?? null);
        }
        if (this.lastAnnounced === null || key) this.lastAnnounced = key ?? '';
        this.data.set(d);
      });
  }

  enableSound(): void {
    if (this.soundEnabled()) return;
    this.audio = new AudioContext();
    this.soundEnabled.set(true);
    document.documentElement.requestFullscreen?.().catch(() => undefined);
  }

  private announce(code: string, room: string | null): void {
    this.flash.set(false);
    setTimeout(() => this.flash.set(true));
    if (!this.soundEnabled()) return;

    this.chime();
    if ('speechSynthesis' in window) {
      const spoken = code.replace('-', ' ').replace(/\b0+(\d)/, '$1');
      const text =
        this.lang === 'sq'
          ? `Numri ${spoken}${room ? `, dhoma ${room}` : ''}`
          : `Number ${spoken}${room ? `, room ${room}` : ''}`;
      const u = new SpeechSynthesisUtterance(text);
      u.lang = this.lang === 'sq' ? 'sq-AL' : 'en-US';
      u.rate = 0.9;
      setTimeout(() => window.speechSynthesis.speak(u), 900);
    }
  }

  private chime(): void {
    const ctx = this.audio;
    if (!ctx) return;
    [880, 660].forEach((freq, i) => {
      const osc = ctx.createOscillator();
      const gain = ctx.createGain();
      osc.frequency.value = freq;
      osc.connect(gain);
      gain.connect(ctx.destination);
      const t = ctx.currentTime + i * 0.35;
      gain.gain.setValueAtTime(0.0001, t);
      gain.gain.exponentialRampToValueAtTime(0.4, t + 0.03);
      gain.gain.exponentialRampToValueAtTime(0.0001, t + 0.3);
      osc.start(t);
      osc.stop(t + 0.32);
    });
  }
}
