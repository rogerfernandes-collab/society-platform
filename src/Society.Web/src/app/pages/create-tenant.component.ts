import { uiErrorMessage } from '../core/problem-details';
import { Component, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TenantApiService } from '../core/tenant-api.service';

@Component({
  selector: 'app-create-tenant',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, ReactiveFormsModule, RouterLink],
  templateUrl: './create-tenant.component.html',
  styleUrl: './create-tenant.component.scss',
})
export class CreateTenantComponent {
  readonly saving = signal(false);
  readonly apiError = signal('');
  readonly form;

  constructor(formBuilder: FormBuilder, private readonly tenantApi: TenantApiService, private readonly router: Router) {
    this.form = formBuilder.nonNullable.group({
      name: ['', [Validators.required, Validators.maxLength(160)]],
      entityType: formBuilder.nonNullable.control<'trust' | 'society'>('trust', Validators.required),
      initialAdminEmail: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    });
  }

  submit(): void {
    this.apiError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.tenantApi.createTenant(this.form.getRawValue()).subscribe({
      next: () => { void this.router.navigate(['/admin/tenants']); },
      error: (error: unknown) => {
        this.apiError.set(uiErrorMessage(error, 'We could not provision this tenant. Your entries are still here; check the details and try again.'));
        this.saving.set(false);
      },
    });
  }
}
