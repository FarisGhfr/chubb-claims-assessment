import { TestBed } from '@angular/core/testing';
import { App } from './app';
import { vi } from 'vitest';

describe('App', () => {
  beforeEach(async () => {
    sessionStorage.removeItem('claims-workspace-session');
    await TestBed.configureTestingModule({
      imports: [App],
    })
      .compileComponents();
  });

  it('restores an unexpired tab session and reloads its data', async () => {
    const payload = btoa(JSON.stringify({ role: 'Officer', sub: 'officer-id', exp: Math.floor(Date.now() / 1000) + 600 })).replace(/=/g, '');
    const token = `header.${payload}.signature`;
    sessionStorage.setItem('claims-workspace-session', JSON.stringify({ token, country: 'sg', username: 'officer' }));
    const fixture = TestBed.createComponent(App); const app = fixture.componentInstance;
    const load = vi.spyOn(app, 'load').mockResolvedValue();
    fixture.detectChanges(); await fixture.whenStable();
    expect(load).toHaveBeenCalled(); expect(app.token).toBe(token); expect(app.role).toBe('Officer'); expect(app.country).toBe('sg');
    app.logout(); expect(sessionStorage.getItem('claims-workspace-session')).toBeNull();
  });

  it('discards an expired saved session', async () => {
    const payload = btoa(JSON.stringify({ role: 'Officer', sub: 'officer-id', exp: 1 })).replace(/=/g, '');
    sessionStorage.setItem('claims-workspace-session', JSON.stringify({ token: `header.${payload}.signature`, country: 'my', username: 'officer' }));
    const fixture = TestBed.createComponent(App); fixture.detectChanges(); await fixture.whenStable();
    expect(fixture.componentInstance.token).toBe(''); expect(sessionStorage.getItem('claims-workspace-session')).toBeNull();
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
    expect(compiled.querySelector('h2')?.textContent).toContain('Welcome back');
  });

  it('renders the first-login password screen after the asynchronous login response', async () => {
    const fixture = TestBed.createComponent(App);
    fixture.autoDetectChanges();
    await fixture.whenStable();
    const app = fixture.componentInstance;
    app.username = 'officer'; app.password = 'temporary';
    const payload = btoa(JSON.stringify({ role: 'Officer' })).replace(/=/g, '');
    let complete!: (value: unknown) => void;
    vi.spyOn(app, 'request').mockReturnValue(new Promise(resolve => { complete = resolve; }));
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!.click();
    await fixture.whenStable();
    complete({ accessToken: `header.${payload}.signature`, mustChangePassword: true });
    await new Promise(resolve => setTimeout(resolve, 0));
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Set your password');
  });

  it('renders an asynchronous request error and re-enables sign-in', async () => {
    const fixture = TestBed.createComponent(App);
    fixture.autoDetectChanges();
    await fixture.whenStable();
    let fail!: (reason: Error) => void;
    vi.spyOn(fixture.componentInstance, 'request').mockReturnValue(new Promise((_, reject) => { fail = reject; }));
    const button = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!;
    button.click();
    await fixture.whenStable();
    expect(button.disabled).toBe(true);
    fail(new Error('Sign-in failed.'));
    await new Promise(resolve => setTimeout(resolve, 0));
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Sign-in failed.');
    expect(button.disabled).toBe(false);
  });

  it('clears sensitive and tenant-specific state when signing out', () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.token = 'token'; app.role = 'Officer'; app.username = 'officer';
    app.claim.description = 'Private incident'; app.fieldAnswers = { phoneNumber: '+60123456789' };
    app.claimant = { username: 'claimant', name: 'Claimant name' }; app.temporaryUsername = 'claimant'; app.temporaryPassword = 'temporary';
    app.history = [{ actorId: 'officer-id' }]; app.notifications = [{ eventId: 'event', claimId: 'claim', claimReference: 'private', eventType: 'Submitted', createdAt: '' }]; app.note = 'Private decision'; app.filterOfficer = 'officer-id';
    app.officers = [{ id: 'officer-id', username: 'officer' }]; app.status = 'Approved'; app.page = 2;
    app.logout();
    expect(app.token).toBe(''); expect(app.username).toBe(''); expect(app.role).toBe('');
    expect(app.claim.description).toBe(''); expect(app.fieldAnswers).toEqual({});
    expect(app.claimant.name).toBe(''); expect(app.temporaryUsername).toBe(''); expect(app.temporaryPassword).toBe(''); expect(app.history).toEqual([]); expect(app.notifications).toEqual([]);
    expect(app.note).toBe(''); expect(app.officers).toEqual([]); expect(app.filterOfficer).toBe(''); expect(app.page).toBe(1);
  });

  it('polls notifications for claimants and stops when they sign out', async () => {
    vi.useFakeTimers();
    try {
      const fixture = TestBed.createComponent(App); const app = fixture.componentInstance;
      fixture.detectChanges();
      const payload = btoa(JSON.stringify({ role: 'Claimant', sub: 'claimant-id', exp: Math.floor(Date.now() / 1000) + 600 })).replace(/=/g, '');
      const request = vi.spyOn(app, 'request').mockImplementation(async (path) => {
        if (path === '/api/auth/login') return { accessToken: `header.${payload}.signature`, mustChangePassword: false };
        if (path.startsWith('/api/claims')) return { items: [], total: 0 };
        return [];
      });
      await app.login();
      await vi.advanceTimersByTimeAsync(5000);
      expect(request.mock.calls.filter(call => call[0] === '/api/notifications')).toHaveLength(2);
      app.logout();
      await vi.advanceTimersByTimeAsync(10000);
      expect(request.mock.calls.filter(call => call[0] === '/api/notifications')).toHaveLength(2);
      fixture.destroy();
    } finally { vi.useRealTimers(); }
  });

  it('shows claimant and officer maintenance only to admins', async () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    app.token = 'token'; app.role = 'Officer'; app.username = 'officer';
    fixture.detectChanges();
    const navigation = () => (fixture.nativeElement as HTMLElement).querySelector('nav')!.textContent!;
    expect(navigation()).toContain('Dashboard'); expect(navigation()).toContain('Settings');
    expect(navigation()).not.toContain('Claimants'); expect(navigation()).not.toContain('Officers');
    const adminFixture = TestBed.createComponent(App);
    adminFixture.componentInstance.token = 'token'; adminFixture.componentInstance.role = 'Admin';
    adminFixture.detectChanges();
    const adminNavigation = (adminFixture.nativeElement as HTMLElement).querySelector('nav')!.textContent!;
    expect(adminNavigation).toContain('Claimants'); expect(adminNavigation).toContain('Officers');
  });

  it('uses the current password entered in settings when updating it', async () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.token = 'token'; app.mustChange = false; app.currentPassword = 'current password'; app.newPassword = 'new password is long';
    const request = vi.spyOn(app, 'request').mockResolvedValue(null);
    await app.changePassword();
    expect(request).toHaveBeenCalledWith('/api/auth/change-password', 'POST', { currentPassword: 'current password', newPassword: 'new password is long' });
    expect(app.token).toBe('');
  });

  it('clears passwords when leaving settings', () => {
    const app = TestBed.createComponent(App).componentInstance;
    app.currentPassword = 'current'; app.newPassword = 'new password';
    app.navigate('dashboard');
    expect(app.currentPassword).toBe(''); expect(app.newPassword).toBe('');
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
    app.claim.description = 'Damage'; app.claim.policyNumber = 'POL-1'; app.claim.incidentDate = '2025-01-01'; app.claim.estimatedLoss = 100; app.fieldAnswers = { incidentLocation: 'Kuala Lumpur' };
    vi.spyOn(app, 'request').mockResolvedValue({ id: 'claim-id' });
    vi.spyOn(app, 'load').mockRejectedValue(new Error('Network error'));
    await app.submitClaim();
    expect(app.message).toContain('Claim submitted, but the list could not refresh');
    expect(app.claim.description).toBe(''); expect(app.fieldAnswers).toEqual({});
  });

  it('shows required Malaysia fields and does not submit invalid claims', async () => {
    const fixture = TestBed.createComponent(App); const app = fixture.componentInstance;
    app.token = 'token'; app.role = 'Claimant'; app.tenantFields = ['phoneNumber', 'incidentLocation'];
    const request = vi.spyOn(app, 'request');
    await app.submitClaim(); fixture.detectChanges();
    expect(request).not.toHaveBeenCalled();
    expect(fixture.nativeElement.textContent).toContain('Phone number is required.');
    expect(fixture.nativeElement.textContent).toContain('Incident location is required.');
    expect(fixture.nativeElement.textContent).toContain('Choose an incident date.');
  });

  it('shows validation problem details returned by the API', async () => {
    const app = TestBed.createComponent(App).componentInstance;
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false, status: 400, json: async () => ({ errors: { IncidentDate: ['Incident date is required.'] } }) }));
    try { await expect(app.request('/api/claims')).rejects.toThrow('Incident date is required.'); } finally { vi.unstubAllGlobals(); }
  });

  it('shows the decision type for claimant notifications', () => {
    const fixture = TestBed.createComponent(App); const app = fixture.componentInstance;
    app.token = 'token'; app.role = 'Claimant'; app.notifications = [{ eventId: 'event', claimId: 'claim', claimReference: 'CL-1', eventType: 'Approved', createdAt: '2026-01-01' }];
    fixture.detectChanges(); expect(fixture.nativeElement.textContent).toContain('Your claim CL-1 was approved.');
  });

  it('offers only other officers who are not already assigned', async () => {
    const fixture = TestBed.createComponent(App); const app = fixture.componentInstance;
    app.token = 'token'; app.role = 'Officer'; app.currentUserId = 'self';
    app.officers = [{ id: 'self', username: 'Me' }, { id: 'assigned', username: 'Assigned' }, { id: 'other', username: 'Other' }];
    app.selected = { id: 'claim', status: 0, assignedOfficerId: 'assigned', extensionData: '{}' } as any;
    fixture.detectChanges();
    expect(app.assignableOfficers().map(o => o.username)).toEqual(['Other']);
    const request = vi.spyOn(app, 'request'); app.officerId = 'self'; await app.action('assign');
    expect(request).not.toHaveBeenCalled(); expect(app.message).toBe('Choose another available officer.');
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
