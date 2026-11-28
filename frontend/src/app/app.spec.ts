import { TestBed } from '@angular/core/testing';
import { App } from './app';
import { vi } from 'vitest';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
    })
      .compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('should render title', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('h1')?.textContent).toContain('Claims workspace');
  });

  it('clears sensitive and tenant-specific state when signing out', () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.token = 'token'; app.role = 'Officer'; app.username = 'officer';
    app.claim.description = 'Private incident'; app.fieldAnswers = { phoneNumber: '+60123456789' };
    app.claimant = { username: 'claimant', name: 'Claimant name' }; app.temporaryUsername = 'claimant'; app.temporaryPassword = 'temporary';
    app.history = [{ actorId: 'officer-id' }]; app.note = 'Private decision'; app.filterOfficer = 'officer-id';
    app.officers = [{ id: 'officer-id', username: 'officer' }]; app.status = 'Approved'; app.page = 2;
    app.logout();
    expect(app.token).toBe(''); expect(app.username).toBe(''); expect(app.role).toBe('');
    expect(app.claim.description).toBe(''); expect(app.fieldAnswers).toEqual({});
    expect(app.claimant.name).toBe(''); expect(app.temporaryUsername).toBe(''); expect(app.temporaryPassword).toBe(''); expect(app.history).toEqual([]);
    expect(app.note).toBe(''); expect(app.officers).toEqual([]); expect(app.filterOfficer).toBe(''); expect(app.page).toBe(1);
  });

  it('clears a previous temporary password before attempting to create another claimant', async () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.temporaryUsername = 'previous'; app.temporaryPassword = 'previous-secret';
    vi.spyOn(app, 'request').mockRejectedValue(new Error('Username already exists.'));
    await app.createClaimant();
    expect(app.temporaryUsername).toBe(''); expect(app.temporaryPassword).toBe('');
    expect(app.message).toBe('Username already exists.');
  });

  it('retains submission success if refreshing the list fails', async () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.claim.description = 'Damage'; app.fieldAnswers = { incidentLocation: 'Kuala Lumpur' };
    vi.spyOn(app, 'request').mockResolvedValue({ id: 'claim-id' });
    vi.spyOn(app, 'load').mockRejectedValue(new Error('Network error'));
    await app.submitClaim();
    expect(app.message).toContain('Claim submitted, but the list could not refresh');
    expect(app.claim.description).toBe(''); expect(app.fieldAnswers).toEqual({});
  });

  it('clears the session and asks for sign-in when an authenticated request returns 401', async () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.token = 'expired-token'; app.claim.description = 'Private incident';
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 401 }));
    try {
      await expect(app.request('/api/claims')).rejects.toThrow('Your session has expired. Please sign in again.');
      expect(app.token).toBe(''); expect(app.claim.description).toBe('');
    } finally { vi.unstubAllGlobals(); }
  });
});
