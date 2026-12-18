import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { StoreApiService } from '../services/store-api.service';
import { ApiProblemDetails, RoleDto } from '../models/store.models';

@Component({
  selector: 'app-admin-roles',
  standalone: true,
  imports: [FormsModule],
  template: `
    <section aria-labelledby="roles-heading">
      <h1 id="roles-heading">Role & Permission Management</h1>

      @if (message()) {
        <div role="status" aria-live="polite" class="success-banner">{{ message() }}</div>
      }
      @if (error()) {
        <div role="alert" aria-live="assertive" class="error-banner">{{ error() }}</div>
      }

      <div class="card">
        <h2>Create New Role</h2>
        <form (ngSubmit)="createRole()">
          <div class="field">
            <label for="roleName">Role Name</label>
            <input id="roleName" name="roleName" [(ngModel)]="newRoleName" placeholder="e.g., FranchiseManager" required />
          </div>

          <fieldset>
            <legend>Select Permissions</legend>
            @for (perm of availablePermissions(); track perm) {
              <label class="checkbox-label">
                <input
                  type="checkbox"
                  [checked]="selectedNewPermissions().includes(perm)"
                  (change)="toggleNewPerm(perm)" />
                {{ perm }}
              </label>
            }
          </fieldset>

          <button type="submit">Create Role</button>
        </form>
      </div>

      <div class="card">
        <h2>Existing Roles</h2>
        @for (role of roles(); track role.id) {
          <div class="role-row">
            <strong>{{ role.name }}</strong> (<code>{{ role.id }}</code>)
            <div class="perm-list">
              @for (perm of availablePermissions(); track perm) {
                <label class="checkbox-label">
                  <input
                    type="checkbox"
                    [checked]="role.permissions.includes(perm)"
                    (change)="toggleRolePerm(role, perm)" />
                  {{ perm }}
                </label>
              }
            </div>
            <button type="button" (click)="saveRolePermissions(role)">Save Permissions</button>
          </div>
        }
      </div>

      <div class="card">
        <h2>Assign Roles to User</h2>
        <form (ngSubmit)="assignUser()">
          <div class="field">
            <label for="assignEmail">User Email</label>
            <input id="assignEmail" name="assignEmail" type="email" [(ngModel)]="targetUserEmail" required />
          </div>
          <fieldset>
            <legend>Roles</legend>
            @for (role of roles(); track role.id) {
              <label class="checkbox-label">
                <input
                  type="checkbox"
                  [checked]="selectedAssignRoleIds().includes(role.id)"
                  (change)="toggleAssignRole(role.id)" />
                {{ role.name }}
              </label>
            }
          </fieldset>
          <button type="submit">Assign Roles</button>
        </form>
      </div>
    </section>
  `
})
export class AdminRolesComponent implements OnInit {
  private readonly api = inject(StoreApiService);

  availablePermissions = signal<string[]>([]);
  roles = signal<RoleDto[]>([]);
  message = signal<string | null>(null);
  error = signal<string | null>(null);

  newRoleName = '';
  selectedNewPermissions = signal<string[]>(['catalogue:read']);
  targetUserEmail = '';
  selectedAssignRoleIds = signal<string[]>([]);

  ngOnInit(): void {
    this.loadData();
  }

  loadData(): void {
    this.api.getAvailablePermissions().subscribe((perms) => this.availablePermissions.set(perms));
    this.api.getRoles().subscribe({
      next: (r) => this.roles.set(r),
      error: (err) => this.handleError(err)
    });
  }

  toggleNewPerm(perm: string): void {
    const current = this.selectedNewPermissions();
    this.selectedNewPermissions.set(
      current.includes(perm) ? current.filter((p) => p !== perm) : [...current, perm]
    );
  }

  createRole(): void {
    this.clearAlerts();
    this.api.createRole(this.newRoleName, this.selectedNewPermissions()).subscribe({
      next: (created) => {
        this.message.set(`Role '${created.name}' created.`);
        this.newRoleName = '';
        this.loadData();
      },
      error: (err) => this.handleError(err)
    });
  }

  toggleRolePerm(role: RoleDto, perm: string): void {
    role.permissions = role.permissions.includes(perm)
      ? role.permissions.filter((p) => p !== perm)
      : [...role.permissions, perm];
  }

  saveRolePermissions(role: RoleDto): void {
    this.clearAlerts();
    this.api.updateRolePermissions(role.id, role.permissions).subscribe({
      next: () => this.message.set(`Updated permissions for '${role.name}'.`),
      error: (err) => this.handleError(err)
    });
  }

  toggleAssignRole(roleId: string): void {
    const current = this.selectedAssignRoleIds();
    this.selectedAssignRoleIds.set(
      current.includes(roleId) ? current.filter((id) => id !== roleId) : [...current, roleId]
    );
  }

  assignUser(): void {
    this.clearAlerts();
    this.api.assignUserRoles(this.targetUserEmail, this.selectedAssignRoleIds()).subscribe({
      next: () => this.message.set(`Roles updated for ${this.targetUserEmail}. User must re-login for new claims.`),
      error: (err) => this.handleError(err)
    });
  }

  private clearAlerts(): void {
    this.message.set(null);
    this.error.set(null);
  }

  private handleError(err: { error?: ApiProblemDetails }): void {
    this.error.set(err.error?.detail || 'Operation failed.');
  }
}
