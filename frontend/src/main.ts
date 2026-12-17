import { Component, ElementRef, OnInit, ViewChild, signal } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Activity, Analyst, ApiError, Detail, Draft, Filters, Queue, ResearchRequest, Status, api, blankDraft, filterQuery, validateDraft } from './models';

@Component({ selector: 'app-root', standalone: true, imports: [CommonModule, FormsModule], templateUrl: './app.html' })
export class App implements OnInit {
  @ViewChild('createDialog') createDialog!: ElementRef<HTMLDialogElement>;
  analysts = signal<Analyst[]>([]);
  queue = signal<Queue>({items: [], summary: {open: 0, inReview: 0, completed: 0, overdue: 0}});
  loading = signal(true); queueError = signal(''); detailLoading = signal(false); detailError = signal('');
  selected = signal<ResearchRequest | null>(null); activity = signal<Activity[]>([]);
  busy = signal(false); conflict = signal(false); notice = signal(''); createError = signal('');
  filters: Filters = {search: '', status: '', priority: '', ownerId: ''};
  draft = blankDraft(); newDraft = blankDraft(); note = '';
  private searchTimer?: ReturnType<typeof setTimeout>; private queueSequence = 0; private detailSequence = 0;
  async ngOnInit() { await this.refresh(); }
  async refresh() {
    await Promise.all([this.loadQueue(), this.loadAnalysts()]);
  }
  async loadAnalysts() {
    try { this.analysts.set(await api<Analyst[]>('/analysts')); }
    catch (error) { this.queueError.set(this.message(error)); }
  }
  async loadQueue() {
    const sequence = ++this.queueSequence;
    this.loading.set(true); this.queueError.set('');
    try { const result = await api<Queue>('/requests?' + filterQuery(this.filters)); if (sequence === this.queueSequence) this.queue.set(result); }
    catch (error) { if (sequence === this.queueSequence) this.queueError.set(this.message(error)); }
    finally { if (sequence === this.queueSequence) this.loading.set(false); }
  }
  search() { clearTimeout(this.searchTimer); this.searchTimer = setTimeout(() => this.loadQueue(), 250); }
  clearFilters() { this.filters = {search: '', status: '', priority: '', ownerId: ''}; this.loadQueue(); }
  async select(id: number) {
    const sequence = ++this.detailSequence;
    this.selected.set(null); this.detailLoading.set(true); this.detailError.set(''); this.conflict.set(false); this.notice.set('');
    try { const detail = await api<Detail>('/requests/' + id); if (sequence === this.detailSequence) { this.apply(detail); this.revealDetail(); } }
    catch (error) { if (sequence === this.detailSequence) this.detailError.set(this.message(error)); }
    finally { if (sequence === this.detailSequence) this.detailLoading.set(false); }
  }
  closeDetail() { this.detailSequence++; this.selected.set(null); this.detailError.set(''); this.detailLoading.set(false); }
  revealDetail() { if (window.matchMedia('(max-width: 950px)').matches) setTimeout(() => document.querySelector('.detail-panel')?.scrollIntoView({behavior: 'instant', block: 'start'})); }
  apply(detail: Detail) {
    this.selected.set(detail.request); this.activity.set(detail.activity);
    const {title, subject, description, priority, ownerId, dueDate} = detail.request;
    this.draft = {title, subject, description, priority, ownerId, dueDate};
    this.conflict.set(false); this.detailError.set(''); this.note = '';
  }
  openCreate() { this.newDraft = blankDraft(); this.createError.set(''); this.createDialog.nativeElement.showModal(); }
  async create(event: Event) {
    event.preventDefault(); const validation = validateDraft(this.newDraft);
    if (validation) { this.createError.set(validation); return; }
    this.busy.set(true); this.createError.set('');
    try { const result = await api<Detail>('/requests', 'POST', this.newDraft); this.apply(result); this.notice.set('Request created.'); this.createDialog.nativeElement.close(); this.revealDetail(); await this.loadQueue(); }
    catch (error) { this.createError.set(this.message(error)); }
    finally { this.busy.set(false); }
  }
  async save(event: Event) {
    event.preventDefault(); const validation = validateDraft(this.draft);
    if (validation) { this.detailError.set(validation); return; }
    await this.mutate('', {version: this.selected()!.version, ...this.draft}, 'PUT', 'Changes saved.');
  }
  async transition() {
    const request = this.selected(); if (!request) return;
    const status: Status = request.status === 'In review' ? 'Completed' : 'In review';
    await this.mutate('/transition', {version: request.version, status}, 'POST', 'Status updated.');
  }
  async addNote(event: Event) {
    event.preventDefault();
    if (!this.note.trim() || this.note.trim().length > 2000) { this.detailError.set('Enter a note between 1 and 2,000 characters.'); return; }
    await this.mutate('/notes', {version: this.selected()!.version, body: this.note.trim()}, 'POST', 'Note added.');
  }
  async mutate(suffix: string, body: unknown, method: string, notice: string) {
    const request = this.selected(); if (!request) return;
    this.busy.set(true); this.detailError.set(''); this.notice.set('');
    try { this.apply(await api<Detail>('/requests/' + request.id + suffix, method, body)); this.notice.set(notice); await this.loadQueue(); }
    catch (error) { this.detailError.set(this.message(error)); if (error instanceof ApiError && error.status === 409) this.conflict.set(true); }
    finally { this.busy.set(false); }
  }
  async reload() { const id = this.selected()?.id; if (id) await this.select(id); }
  overdue(request: ResearchRequest) { return request.status !== 'Completed' && request.dueDate < new Date().toISOString().slice(0, 10); }
  initials(name: string) { return name === 'Unassigned' ? '—' : name.split(' ').map(part => part[0]).slice(0, 2).join(''); }
  message(error: unknown) { return error instanceof Error ? error.message : 'Something went wrong. Please try again.'; }
}
bootstrapApplication(App).catch(error => console.error(error));
