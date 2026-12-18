import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { StoreApiService } from '../services/store-api.service';
import { AuthService } from '../services/auth.service';
import { ApiProblemDetails } from '../models/store.models';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <section class="auth-card" aria-labelledby="login-heading">
      <h1 id="login-heading">Sign In</h1>

      @if (error()) {
        <div role="alert" aria-live="assertive" class="error-banner">{{ error() }}</div>
      }

      <form (ngSubmit)="submit()">
        <div class="field">
          <label for="email">Email</label>
          <input id="email" name="email" type="email" [(ngModel)]="email" required autocomplete="email" />
        </div>

        <div class="field">
          <label for="password">Password</label>
          <input id="password" name="password" type="password" [(ngModel)]="password" required autocomplete="current-password" />
        </div>

        <button type="submit" [disabled]="loading()">
          {{ loading() ? 'Signing in...' : 'Sign In' }}
        </button>
      </form>

      <div class="demo-accounts">
        <p><strong>Quick Demo Login (Password123!):</strong></p>
        <button type="button" (click)="fillDemo('asha@iplstore.in')">Asha (Customer)</button>
        <button type="button" (click)="fillDemo('ravi@iplstore.in')">Ravi (Customer)</button>
        <button type="button" (click)="fillDemo('admin@iplstore.in')">Admin</button>
      </div>

      <p>Don't have an account? <a routerLink="/signup">Create an account</a></p>
    </section>
  `
})
export class LoginComponent {
  private readonly api = inject(StoreApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  email = '';
  password = '';
  loading = signal(false);
  error = signal<string | null>(null);

  fillDemo(demoEmail: string): void {
    this.email = demoEmail;
    this.password = 'Password123!';
    this.submit();
  }

  submit(): void {
    this.loading.set(true);
    this.error.set(null);

    this.api.login(this.email, this.password).subscribe({
      next: (res) => {
        this.auth.setSession(res);
        this.loading.set(false);
        this.router.navigateByUrl('/products');
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Login failed. Please check your credentials.');
        this.loading.set(false);
      }
    });
  }
}
