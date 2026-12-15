import { Component, signal } from '@angular/core';

@Component({
  selector: 'app-onboarding-link',
  template: `
    <div class="share">
      <label>Onboarding link <input #link readonly [value]="url" (focus)="link.select()"></label>
      <button type="button" (click)="copy(link)">Copy link</button>
      <small role="status">{{ notice() }}</small>
    </div>
  `,
  styles: [`.share{display:flex;flex-wrap:wrap;align-items:end;gap:8px;margin:12px 0;color:#315b47;font-size:12px}.share label{display:grid;gap:5px}.share input{padding:8px;border:1px solid #dce4dd;border-radius:5px;min-width:230px;color:#294638}.share button{padding:9px 12px;border:0;border-radius:5px;background:#edf3ef;color:#315b47;cursor:pointer}.share small{min-height:1em}`],
})
export class OnboardingLinkComponent {
  readonly url = new URL('/onboarding', window.location.origin).href;
  readonly notice = signal('');
  async copy(input: HTMLInputElement): Promise<void> {
    try { await navigator.clipboard.writeText(this.url); this.notice.set('Link copied.'); }
    catch { input.focus(); input.select(); this.notice.set('Select and copy the link.'); }
  }
}
