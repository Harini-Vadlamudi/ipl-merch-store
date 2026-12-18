import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { StoreApiService } from '../services/store-api.service';
import { AuthService } from '../services/auth.service';
import { ApiProblemDetails } from '../models/store.models';

@Component({
  selector: 'app-signup',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <section class="auth-card" aria-labelledby="signup-heading">
      <h1 id="signup-heading">Create Account</h1>

      @if (error()) {
        <div role="alert" aria-live="assertive" class="error-banner">{{ error() }}</div>
      }

      <form (ngSubmit)="submit()">
        <div class="field">
          <label for="fullName">Full Name</label>
          <input id="fullName" name="fullName" type="text" [(ngModel)]="fullName" required />
        </div>

        <div class="field">
          <label for="signupEmail">Email</label>
          <input id="signupEmail" name="email" type="email" [(ngModel)]="email" required />
        </div>

        <div class="field">
          <label for="signupPassword">Password (min 6 chars)</label>
          <input id="signupPassword" name="password" type="password" [(ngModel)]="password" minlength="6" required />
        </div>

        <button type="submit" [disabled]="loading()">
          {{ loading() ? 'Creating account...' : 'Sign Up' }}
        </button>
      </form>

      <p>Already registered? <a routerLink="/login">Sign in</a></p>
    </section>
  `
})
export class SignupComponent {
  private readonly api = inject(StoreApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  fullName = '';
  email = '';
  password = '';
  loading = signal(false);
  error = signal<string | null>(null);

  submit(): void {
    this.loading.set(true);
    this.error.set(null);

    this.api.signup(this.email, this.fullName, this.password).subscribe({
      next: (res) => {
        this.auth.setSession(res);
        this.loading.set(false);
        this.router.navigateByUrl('/products');
      },
      error: (err) => {
        const problem = err.error as ApiProblemDetails | undefined;
        this.error.set(problem?.detail || 'Signup failed.');
        this.loading.set(false);
      }
    });
  }
}
