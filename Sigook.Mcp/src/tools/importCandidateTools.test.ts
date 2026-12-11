import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { CatalogCache } from '../api/catalogCache.js';
import type { SigookApi } from '../api/sigookApi.js';
import type { AgencyRequestListModel, CandidateCreateModel } from '../models/apiModels.js';
import { importCandidate } from './importCandidateTools.js';
import type { Services } from './services.js';

const request: AgencyRequestListModel = {
  id: 'request-1',
  agencyId: 'agency-2',
  numberId: 2549,
  jobTitle: 'Forklift Operator',
  companyFullName: 'Moca',
  requestStatus: 1,
  workersQuantity: 5,
  workersQuantityWorking: 0
};

function services(found: AgencyRequestListModel | undefined) {
  const created: CandidateCreateModel[] = [];
  const api = {
    getCandidates: () => Promise.resolve({ items: [] }),
    createCandidate: (model: CandidateCreateModel) => {
      created.push(model);
      return Promise.resolve({ success: true, value: { id: 'candidate-1' } });
    },
    addApplicant: () => Promise.resolve({ success: true, value: {} })
  } as unknown as SigookApi;
  const catalog = {
    request: () => Promise.resolve(found),
    sourceId: () => Promise.resolve('source-1')
  } as unknown as CatalogCache;
  return { created, services: { api, catalog } as unknown as Services };
}

const row = (requestNumberId?: number) => ({ name: 'Ana Smith', phone: '4165551234', countryCode: 'USA', hasVehicle: false, requestNumberId });

test('import creates the candidate in the agency of the request', async () => {
  const { created, services: deps } = services(request);

  const outcome = await importCandidate(row(2549), deps, new AbortController().signal);

  assert.equal(outcome.success, true);
  assert.equal(created[0]?.agencyId, 'agency-2');
});

test('import without request leaves the agency to the API default', async () => {
  const { created, services: deps } = services(undefined);

  await importCandidate(row(), deps, new AbortController().signal);

  assert.equal(created[0]?.agencyId, undefined);
});
