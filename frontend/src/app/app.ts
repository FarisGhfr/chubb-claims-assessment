import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

type Item = { id: string; reference: string; status: number; type: number; policyNumber: string; incidentDate: string; description: string; extensionData: string; estimatedLoss: number; currency: string; version: string; assignedOfficerId: string | null; submittedAt: string; decisionNote: string | null; approvedAmount: number | null };

@Component({ selector: 'app-root', imports: [CommonModule, FormsModule], templateUrl: './app.html', styleUrl: './app.css' })
export class App {
  country = 'my'; username = ''; password = ''; newPassword = ''; token = ''; role = ''; mustChange = false; message = ''; busy = false;
  claim = { type: 0, policyNumber: '', incidentDate: '', description: '', estimatedLoss: 0, currency: 'MYR', phoneNumber: '', incidentLocation: '' };
  claimant = { username: '', name: '' }; temporaryPassword = ''; items: Item[] = []; summary: any = null; page = 1; total = 0; status = ''; unassigned = false; sort = 'newest';
  tenantFields: string[] = []; fieldAnswers: Record<string, string> = {};
  selected: Item | null = null; history: any[] = []; note = ''; amount = 0; officerId = ''; filterOfficer = ''; officers: { id: string; username: string }[] = [];
  countries = [{ code: 'my', name: 'Malaysia' }, { code: 'sg', name: 'Singapore' }, { code: 'kh', name: 'Cambodia' }, { code: 'id', name: 'Indonesia' }, { code: 'ph', name: 'Philippines' }, { code: 'th', name: 'Thailand' }];
  statuses = ['Submitted', 'In review', 'Approved', 'Rejected'];
  async request(path: string, method = 'GET', body?: unknown): Promise<any> {
    const response = await fetch(`http://localhost:5080${path}`, { method, headers: { 'Content-Type': 'application/json', ...(this.token ? { Authorization: `Bearer ${this.token}` } : {}) }, ...(body === undefined ? {} : { body: JSON.stringify(body) }) });
    if (!response.ok) { let error = `Request failed (${response.status})`; try { const data = await response.json(); error = data.error || error; } catch {} throw new Error(error); }
    return response.status === 204 ? null : response.json();
  }
  async run(action: () => Promise<void>) { this.message = ''; this.busy = true; try { await action(); } catch (e) { this.message = e instanceof Error ? e.message : 'Request failed'; } finally { this.busy = false; } }
  login() { return this.run(async () => { const result = await this.request('/api/auth/login', 'POST', { country: this.country, username: this.username, password: this.password }); this.token = result.accessToken; this.mustChange = result.mustChangePassword; const payload = JSON.parse(atob(this.token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))); this.role = payload.role; if (!this.mustChange) { this.password = ''; await this.load(); } }); }
  changePassword() { return this.run(async () => { await this.request('/api/auth/change-password', 'POST', { currentPassword: this.password, newPassword: this.newPassword }); this.token = ''; this.password = ''; this.newPassword = ''; this.mustChange = false; this.message = 'Password changed. Please sign in again.'; }); }
  logout() { this.token = ''; this.password = ''; this.selected = null; this.temporaryPassword = ''; this.items = []; this.summary = null; }
  async load() { const params = new URLSearchParams({ page: String(this.page), pageSize: '10', sort: this.sort }); if (this.status) params.set('status', this.status); if (this.unassigned) params.set('unassigned', 'true'); else if (this.filterOfficer) params.set('officerId', this.filterOfficer); const result = await this.request(`/api/claims?${params}`); this.items = result.items; this.total = result.total; if (this.role === 'Officer') { this.summary = await this.request('/api/claims/summary'); this.officers = await this.request('/api/officers'); } else { this.tenantFields = await this.request('/api/tenant/fields'); } }
  officerName(id: string | null) { return id ? this.officers.find(o => o.id === id)?.username ?? 'Unavailable officer' : 'Unassigned'; }
  extraFields(item: Item): Record<string, string> { try { return JSON.parse(item.extensionData); } catch { return {}; } }
  refresh() { return this.run(async () => this.load()); }
  createClaimant() { return this.run(async () => { const result = await this.request('/api/claimants', 'POST', this.claimant); this.temporaryPassword = result.temporaryPassword; this.claimant = { username: '', name: '' }; }); }
  submitClaim() { return this.run(async () => { const c = this.claim; await this.request('/api/claims', 'POST', { type: Number(c.type), policyNumber: c.policyNumber, incidentDate: c.incidentDate, description: c.description, estimatedLoss: Number(c.estimatedLoss), currency: c.currency.toUpperCase(), extensionData: Object.fromEntries(this.tenantFields.map(field => [field, this.fieldAnswers[field] ?? ''])) }); this.message = 'Claim submitted.'; await this.load(); }); }
  open(id: string) { return this.run(async () => { const data = await this.request(`/api/claims/${id}`); this.selected = data.claim; this.history = data.history; }); }
  action(action: string) { if (!this.selected) return; return this.run(async () => { const id = this.selected!.id; await this.request(`/api/claims/${id}/action`, 'POST', { action, version: this.selected!.version, officerId: this.officerId || null, amount: action === 'approve' ? Number(this.amount) : null, note: this.note || null }); const data = await this.request(`/api/claims/${id}`); this.selected = data.claim; this.history = data.history; await this.load(); }); }
}
