import { Routes } from '@angular/router';
import { loginGuard, productAdminGuard, tenantWorkspaceGuard, workspaceGuard } from './core/auth.guards';
export const routes: Routes = [
  { path: 'onboarding', loadComponent: () => import('./pages/onboarding.component').then((m) => m.OnboardingComponent) },
  { path: '', pathMatch: 'full', redirectTo: 'workspace' },
  { path: 'login', loadComponent: () => import('./pages/login-page.component').then((m) => m.LoginPageComponent), canActivate: [loginGuard] },
  { path: 'workspace', canActivate: [workspaceGuard], loadComponent: () => import('./pages/status-page.component').then((m) => m.StatusPageComponent) },
  {
    path: 'admin',
    loadComponent: () => import('./layouts/admin-shell.component').then((m) => m.AdminShellComponent),
    canActivate: [productAdminGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'tenants' },
      { path: 'tenants/new', loadComponent: () => import('./pages/create-tenant.component').then((m) => m.CreateTenantComponent) },
      { path: 'tenants', loadComponent: () => import('./pages/tenant-directory.component').then((m) => m.TenantDirectoryComponent) },
    ],
  },
  {
    path: 'tenant',
    loadComponent: () => import('./layouts/tenant-shell.component').then((m) => m.TenantShellComponent),
    canActivate: [tenantWorkspaceGuard],
    children: [
      { path: '', loadComponent: () => import('./pages/tenant-home.component').then((m) => m.TenantHomeComponent) },
      { path: ':tenantId', pathMatch: 'full', redirectTo: ':tenantId/profile' },
      { path: ':tenantId/profile', loadComponent: () => import('./pages/tenant-profile.component').then((m) => m.TenantProfileComponent) },
      { path: ':tenantId/settings', loadComponent: () => import('./pages/accounting-settings.component').then((m) => m.AccountingSettingsComponent) },
      { path: ':tenantId/chart', loadComponent: () => import('./pages/chart-of-accounts.component').then((m) => m.ChartOfAccountsComponent) },
      { path: ':tenantId/opening-balances', loadComponent: () => import('./pages/opening-balances.component').then((m) => m.OpeningBalancesComponent) },
      { path: ':tenantId/receipts', loadComponent: () => import('./features/receipts/receipts.component').then(m => m.ReceiptsComponent) },
      { path: ':tenantId/imports', loadComponent: () => import('./features/imports/import-batches.component').then(m => m.ImportBatchesComponent) },
      { path: ':tenantId/reports', loadComponent: () => import('./features/reporting/financial-statements.component').then(m => m.FinancialStatementsComponent) },
      { path: ':tenantId/transactions', loadComponent: () => import('./features/transactions/transactions.component').then(m => m.TransactionsComponent) },
      { path: ':tenantId/fiscal-year', loadComponent: () => import('./features/transactions/fiscal-year.component').then(m => m.FiscalYearComponent) },
      { path: ':tenantId/transactions/new', loadComponent: () => import('./features/transactions/transaction-editor.component').then(m => m.TransactionEditorComponent) },
      { path: ':tenantId/transactions/:id/edit', loadComponent: () => import('./features/transactions/transaction-editor.component').then(m => m.TransactionEditorComponent) },
      { path: ':tenantId/transactions/:id', loadComponent: () => import('./features/transactions/transaction-detail.component').then(m => m.TransactionDetailComponent) },
      { path: ':tenantId/users', loadComponent: () => import('./pages/tenant-user-admin.component').then((m) => m.TenantUserAdminComponent) },
    ],
  },
  {
    path: 'access-denied',
    loadComponent: () => import('./pages/status-page.component').then((m) => m.StatusPageComponent),
    data: { code: '403', title: 'Access denied', description: 'This workspace is not available to the signed-in account.' },
  },
  { path: '**', loadComponent: () => import('./pages/status-page.component').then((m) => m.StatusPageComponent) },
];
