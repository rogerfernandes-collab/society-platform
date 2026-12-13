import { Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

@Component({
  selector: 'app-status-page',
  imports: [RouterLink],
  template: `
    <main class="status-page">
      <span class="status-number">{{ code }}</span>
      <div class="eyebrow">SOCIETY PLATFORM</div>
      <h1>{{ title }}</h1>
      <p>{{ description }}</p>
      <a routerLink="/workspace">Return to your workspace <span>→</span></a>
    </main>
  `,
  styles: [`
    :host { display:block; min-height:100vh; background:#f7f8f6; }
    .status-page { display:flex; min-height:100vh; flex-direction:column; justify-content:center; align-items:center; padding:28px; text-align:center; }
    .status-number { color:#dce9dc; font-family:Georgia,serif; font-size:clamp(100px,20vw,180px); line-height:.9; }
    .eyebrow { margin-top:22px; color:#648475; font-size:9px; font-weight:800; letter-spacing:.15em; }
    h1 { margin:12px 0 7px; color:#203b30; font-family:Georgia,serif; font-size:29px; font-weight:400; }
    p { max-width:400px; color:#738078; font-size:12px; line-height:1.7; }
    a { display:inline-flex; gap:8px; margin-top:14px; color:#28614e; font-size:11px; font-weight:650; text-decoration:none; }
  `],
})
export class StatusPageComponent {
  private readonly data = inject(ActivatedRoute).snapshot.data;
  readonly code = this.data['code'] ?? '404';
  readonly title = this.data['title'] ?? 'Page not found';
  readonly description = this.data['description'] ?? 'The page may have moved or the link may be incorrect.';
}
