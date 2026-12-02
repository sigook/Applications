import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { InvitationRecipientModel, RequestInvitationPreviewModel } from '../models/apiModels.js';
import { summarizePreview } from './invitationTools.js';

const recipient = (name: string, city: string): InvitationRecipientModel =>
  ({ id: `${name}-id`, name, email: `${name}@mail.com`, city, skills: ['Forklift Operator'] });

const preview = (overrides: Partial<RequestInvitationPreviewModel> = {}): RequestInvitationPreviewModel => ({
  requestId: 'r1',
  numberId: 2549,
  jobTitle: 'Forklift Operator',
  jobPosition: 'Forklift',
  requestCity: 'Mississauga',
  requestProvince: 'ON',
  skillTerms: ['Forklift Operator', 'Forklift'],
  cities: ['Brampton', 'Mississauga'],
  canBeSent: true,
  warnings: [],
  workers: [],
  candidates: [],
  ...overrides
});

test('summary counts recipients per city, keeping cities without anyone', () => {
  const summary = summarizePreview(preview({
    workers: [recipient('ana', 'Mississauga'), recipient('bob', 'Mississauga')],
    candidates: [recipient('cara', 'Mississauga')]
  }));

  assert.deepEqual(summary.totals, { workers: 2, candidates: 1 });
  assert.deepEqual(summary.byCity, [
    { city: 'Brampton', workers: 0, candidates: 0 },
    { city: 'Mississauga', workers: 2, candidates: 1 }
  ]);
});

test('summary keeps name, email, city and skills of each recipient and drops ids', () => {
  const summary = summarizePreview(preview({ workers: [recipient('ana', 'Brampton')] }));

  assert.deepEqual(summary.workers, [{ name: 'ana', email: 'ana@mail.com', city: 'Brampton', skills: ['Forklift Operator'] }]);
  assert.equal(summary.requestCity, 'Mississauga');
  assert.deepEqual(summary.skillTerms, ['Forklift Operator', 'Forklift']);
});

test('summary passes warnings and canBeSent through', () => {
  const summary = summarizePreview(preview({ canBeSent: false, warnings: ['The invitation must be sent it only once every 7 days.'] }));

  assert.equal(summary.canBeSent, false);
  assert.deepEqual(summary.warnings, ['The invitation must be sent it only once every 7 days.']);
});
