import { Injectable, computed, signal } from '@angular/core';
import { AuthResponse } from '../models/store.models';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly storageKey = 'ipl_store_auth';
  private readonly sessionState = signal<AuthResponse | null>(this.loadInitial());

  readonly user = this.sessionState.asReadonly();
  readonly isLoggedIn = computed(() => this.sessionState() !== null);
  readonly token = computed(() => this.sessionState()?.accessToken ?? null);

  hasPermission(permission: string): boolean {
    return this.sessionState()?.permissions.includes(permission) ?? false;
  }

  setSession(auth: AuthResponse): void {
    sessionStorage.setItem(this.storageKey, JSON.stringify(auth));
    this.sessionState.set(auth);
  }

  logout(): void {
    sessionStorage.removeItem(this.storageKey);
    this.sessionState.set(null);
  }

  private loadInitial(): AuthResponse | null {
    const raw = sessionStorage.getItem(this.storageKey);
    return raw ? (JSON.parse(raw) as AuthResponse) : null;
  }
}