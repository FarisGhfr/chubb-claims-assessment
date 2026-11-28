import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

type Item = { id: string; reference: string; status: number; type: number; policyNumber: string; incidentDate: string; description: string; extensionData: string; estimatedLoss: number; currency: string; version: string; assignedOfficerId: string | null; submittedAt: string; decisionNote: string | null; approvedAmount: number | null };

@Component({ selector: 'app-root', imports: [CommonModule, FormsModule], templateUrl: './app.html', styleUrl: './app.css' })
export class App implements OnInit, OnDestroy {
  private readonly changeDetector = inject(ChangeDetectorRef);
  private readonly sessionKey = 'claims-workspace-session';
  private notificationTimer: ReturnType<typeof setInterval> | null = null;
  country = 'my'; username = ''; password = ''; currentPassword = ''; newPassword = ''; token = ''; role = ''; mustChange = false; message = ''; busy = false;
  currentUserId = '';
  nav: 'dashboard' | 'claimants' | 'officers' | 'settings' = 'dashboard';
  claim = { type: 0, policyNumber: '', incidentDate: '', description: '', estimatedLoss: 0, currency: 'MYR', phoneNumber: '', incidentLocation: '' };
  claimant = { username: '', name: '' }; officer = { username: '' }; temporaryUsername = ''; temporaryPassword = ''; items: Item[] = []; summary: any = null; page = 1; total = 0; status = ''; unassigned = false; sort = 'newest';
  tenantFields: string[] = []; fieldAnswers: Record<string, string> = {};
  claimErrors: Record<string, string> = {};
  notifications: { eventId: string; claimId: string; claimReference: string; eventType: string; createdAt: string }[] = [];
  selected: Item | null = null; history: any[] = []; note = ''; amount = 0; officerId = ''; filterOfficer = ''; officers: { id: string; username: string }[] = []; claimants: { id: string; username: string; name: string }[] = [];
  countries = [{ code: 'my', name: 'Malaysia' }, { code: 'sg', name: 'Singapore' }, { code: 'kh', name: 'Cambodia' }, { code: 'id', name: 'Indonesia' }, { code: 'ph', name: 'Philippines' }, { code: 'th', name: 'Thailand' }];
  statuses = ['Submitted', 'In review', 'Approved', 'Rejected'];
  async request(path: string, method = 'GET', body?: unknown): Promise<any> {
    const requestToken = this.token;
    const response = await fetch(`http://localhost:5080${path}`, { method, headers: { 'Content-Type': 'application/json', ...(requestToken ? { Authorization: `Bearer ${requestToken}` } : {}) }, ...(body === undefined ? {} : { body: JSON.stringify(body) }) });
    if (!response.ok) { if (response.status === 401 && requestToken && this.token === requestToken && path !== '/api/auth/change-password') { this.logout(); throw new Error('Your session has expired. Please sign in again.'); } let error = `Request failed (${response.status}). Please check your details and try again.`; try { const data = await response.json(); const details = data.errors && Object.values(data.errors).flat().filter((v): v is string => typeof v === 'string'); error = (typeof data.error === 'string' && data.error) || (details && details.join(' ')) || (typeof data.detail === 'string' && data.detail) || (typeof data.title === 'string' && data.title) || error; } catch {} throw new Error(error); }
    return response.status === 204 ? null : response.json();
  }
  async run(action: () => Promise<void>) { if (this.busy) return; this.message = ''; this.busy = true; try { await action(); } catch (e) { this.message = e instanceof Error ? e.message : 'Request failed'; } finally { this.busy = false; this.changeDetector.markForCheck(); } }
  login() { return this.run(async () => { const result = await this.request('/api/auth/login', 'POST', { country: this.country, username: this.username, password: this.password }); this.token = result.accessToken; this.mustChange = result.mustChangePassword; const payload = JSON.parse(atob(this.token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))); this.role = payload.role; this.currentUserId = payload.sub ?? ''; if (!this.mustChange) { this.password = ''; try { sessionStorage.setItem(this.sessionKey, JSON.stringify({ token: this.token, country: this.country, username: this.username })); } catch { /* Sign-in still works without browser storage. */ } await this.load(); if (this.role === 'Claimant') this.startNotificationPolling(); } }); }
  changePassword() { return this.run(async () => { await this.request('/api/auth/change-password', 'POST', { currentPassword: this.mustChange ? this.password : this.currentPassword, newPassword: this.newPassword }); this.logout(); this.message = 'Password changed. Please sign in again.'; }); }
  logout() {
    this.stopNotificationPolling();
    try { sessionStorage.removeItem(this.sessionKey); } catch { /* Storage may be unavailable. */ }
    this.token = ''; this.username = ''; this.password = ''; this.currentPassword = ''; this.newPassword = ''; this.role = ''; this.currentUserId = ''; this.mustChange = false; this.message = ''; this.nav = 'dashboard';
    this.claim = { type: 0, policyNumber: '', incidentDate: '', description: '', estimatedLoss: 0, currency: 'MYR', phoneNumber: '', incidentLocation: '' };
    this.claimant = { username: '', name: '' }; this.officer = { username: '' }; this.temporaryUsername = ''; this.temporaryPassword = ''; this.items = []; this.summary = null; this.page = 1; this.total = 0;
    this.status = ''; this.unassigned = false; this.sort = 'newest'; this.tenantFields = []; this.fieldAnswers = {}; this.notifications = []; this.selected = null; this.history = [];
    this.claimErrors = {};
    this.note = ''; this.amount = 0; this.officerId = ''; this.filterOfficer = ''; this.officers = []; this.claimants = [];
  }
  ngOnInit() { void this.restoreSession(); }
  async restoreSession() {
    let saved: { token: string; country: string; username: string };
    let payload: { exp: number; role: string; sub: string };
    try {
      const value = sessionStorage.getItem(this.sessionKey); if (!value) return;
      saved = JSON.parse(value); payload = JSON.parse(atob(saved.token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')));
      if (typeof payload.exp !== 'number' || payload.exp * 1000 <= Date.now() || !['Admin', 'Officer', 'Claimant'].includes(payload.role) || typeof payload.sub !== 'string' || typeof saved.username !== 'string' || !this.countries.some(c => c.code === saved.country)) throw new Error('Invalid or expired session');
    } catch { this.logout(); return; }
    this.token = saved.token; this.country = saved.country; this.username = saved.username; this.role = payload.role; this.currentUserId = payload.sub;
    await this.run(async () => { await this.load(); if (this.role === 'Claimant') this.startNotificationPolling(); });
  }
  ngOnDestroy() { this.stopNotificationPolling(); }
  private stopNotificationPolling() { if (this.notificationTimer !== null) { clearInterval(this.notificationTimer); this.notificationTimer = null; } }
  private startNotificationPolling() {
    this.stopNotificationPolling();
    this.notificationTimer = setInterval(async () => {
      const session = this.token;
      try { const updates = await this.request('/api/notifications'); if (session && this.token === session) this.notifications = updates; }
      catch (error) { if (error instanceof Error && error.message === 'Your session has expired. Please sign in again.') this.message = error.message; }
      finally { this.changeDetector.markForCheck(); }
    }, 5000);
  }
  async load() { if (this.role !== 'Admin') { const params = new URLSearchParams({ page: String(this.page), pageSize: '10', sort: this.sort }); if (this.status) params.set('status', this.status); if (this.unassigned) params.set('unassigned', 'true'); else if (this.filterOfficer) params.set('officerId', this.filterOfficer); const result = await this.request(`/api/claims?${params}`); this.items = result.items; this.total = result.total; } if (this.role === 'Officer' || this.role === 'Admin') { this.summary = await this.request('/api/claims/summary'); this.officers = await this.request('/api/officers'); if (this.role === 'Admin') this.claimants = await this.request('/api/claimants'); } else { this.tenantFields = await this.request('/api/tenant/fields'); this.notifications = await this.request('/api/notifications'); } }
  officerName(id: string | null) { return id ? this.officers.find(o => o.id === id)?.username ?? 'Unavailable officer' : 'Unassigned'; }
  assignableOfficers() { return this.officers.filter(o => o.id.toLowerCase() !== this.currentUserId.toLowerCase() && o.id.toLowerCase() !== this.selected?.assignedOfficerId?.toLowerCase()); }
  extraFields(item: Item): Record<string, string> { try { return JSON.parse(item.extensionData); } catch { return {}; } }
  refresh() { return this.run(async () => this.load()); }
  createClaimant() { return this.run(async () => { this.temporaryUsername = ''; this.temporaryPassword = ''; const result = await this.request('/api/claimants', 'POST', this.claimant); this.temporaryUsername = result.username; this.temporaryPassword = result.temporaryPassword; this.claimant = { username: '', name: '' }; this.claimants = await this.request('/api/claimants'); }); }
  createOfficer() { return this.run(async () => { this.temporaryUsername = ''; this.temporaryPassword = ''; const result = await this.request('/api/officers', 'POST', this.officer); this.temporaryUsername = result.username; this.temporaryPassword = result.temporaryPassword; this.officer = { username: '' }; this.officers = await this.request('/api/officers'); }); }
  navigate(page: 'dashboard' | 'claimants' | 'officers' | 'settings') { this.nav = page; this.message = ''; this.temporaryUsername = ''; this.temporaryPassword = ''; this.currentPassword = ''; this.newPassword = ''; this.selected = null; }
  countryName() { return this.countries.find(c => c.code === this.country)?.name ?? this.country; }
  submitClaim() { return this.run(async () => { const c = this.claim; this.claimErrors = {}; if (!c.policyNumber.trim() || c.policyNumber.length > 100) this.claimErrors['policyNumber'] = 'Enter a policy number (maximum 100 characters).'; if (!c.incidentDate) this.claimErrors['incidentDate'] = 'Choose an incident date.'; else if (c.incidentDate > new Date().toISOString().slice(0, 10)) this.claimErrors['incidentDate'] = 'Incident date cannot be in the future.'; if (!c.description.trim() || c.description.length > 4000) this.claimErrors['description'] = 'Describe what happened (maximum 4,000 characters).'; const amount = Number(c.estimatedLoss); if (!Number.isFinite(amount) || amount <= 0 || amount > 9999999999999999.99 || Math.abs(amount * 100 - Math.round(amount * 100)) > 1e-7) this.claimErrors['estimatedLoss'] = 'Enter an amount greater than zero with at most two decimal places.'; if (!/^[a-zA-Z]{3}$/.test(c.currency ?? '')) this.claimErrors['currency'] = 'Enter a three-letter currency code, such as MYR.'; for (const field of this.tenantFields) { const label = field === 'phoneNumber' ? 'Phone number' : field === 'incidentLocation' ? 'Incident location' : field; const value = (this.fieldAnswers[field] ?? '').trim(); if (!value) this.claimErrors[field] = `${label} is required.`; else if (value.length > 250) this.claimErrors[field] = `${label} must be 250 characters or fewer.`; } if (Object.keys(this.claimErrors).length) { this.message = 'Please correct the highlighted fields.'; return; } await this.request('/api/claims', 'POST', { type: Number(c.type), policyNumber: c.policyNumber, incidentDate: c.incidentDate, description: c.description, estimatedLoss: amount, currency: c.currency.toUpperCase(), extensionData: Object.fromEntries(this.tenantFields.map(field => [field, this.fieldAnswers[field] ?? ''])) }); this.claim = { type: 0, policyNumber: '', incidentDate: '', description: '', estimatedLoss: 0, currency: 'MYR', phoneNumber: '', incidentLocation: '' }; this.fieldAnswers = {}; this.message = 'Claim submitted.'; try { await this.load(); } catch { this.message = 'Claim submitted, but the list could not refresh. Please refresh the list.'; } }); }
  open(id: string) { return this.run(async () => { const data = await this.request(`/api/claims/${id}`); this.selected = data.claim; this.officerId = ''; this.history = data.history; }); }
  action(action: string) { if (!this.selected) return; return this.run(async () => { if (action === 'assign' && !this.assignableOfficers().some(o => o.id === this.officerId)) { this.message = 'Choose another available officer.'; return; } const id = this.selected!.id; await this.request(`/api/claims/${id}/action`, 'POST', { action, version: this.selected!.version, officerId: this.officerId || null, amount: action === 'approve' ? Number(this.amount) : null, note: this.note || null }); const data = await this.request(`/api/claims/${id}`); this.selected = data.claim; this.officerId = ''; this.history = data.history; await this.load(); }); }
}
