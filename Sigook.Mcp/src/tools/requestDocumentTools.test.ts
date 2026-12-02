import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { AgencyWorkerRequestModel, RequestApplicantDetailModel, WorkerDocumentsDetail } from '../models/apiModels.js';
import { mergeRequestPeople, missingFiles, unknownWorkerIds } from './requestDocumentTools.js';
import { hasWorkerDocument } from './workerDocumentTools.js';

const ANA = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const LUIS = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';

const worker = (workerProfileId: string, name: string, workerRequestStatus: number): AgencyWorkerRequestModel =>
  ({ id: `wr-${name}`, workerProfileId, name, email: `${name}@mail.com`, workerRequestStatus });

const applicant = (overrides: Partial<RequestApplicantDetailModel>): RequestApplicantDetailModel =>
  ({ id: 'ra', name: 'x', status: 1, ...overrides });

const detail = (overrides: Partial<WorkerDocumentsDetail> = {}): WorkerDocumentsDetail => ({
  id: ANA,
  firstName: 'Ana',
  lastName: 'Diaz',
  socialInsuranceExpire: false,
  havePoliceCheckBackground: false,
  licenses: [],
  certificates: [],
  otherDocuments: [],
  ...overrides
});

test('merges assigned workers and worker applicants once, with every status on the request', () => {
  const people = mergeRequestPeople(
    [worker(ANA, 'Ana', 3), worker(LUIS, 'Luis', 4)],
    [applicant({ workerProfileId: ANA, name: 'Ana', status: 3 })]
  );
  assert.deepEqual(people.workers.map(item => [item.name, item.onRequest]), [
    ['Ana', ['Worker Booked', 'Applicant Confirmed']],
    ['Luis', ['Worker Finished']]
  ]);
});

test('candidate applicants are listed apart and never as workers', () => {
  const people = mergeRequestPeople([], [applicant({ candidateId: 'c1', name: 'Pedro', email: 'p@mail.com', status: 2 })]);
  assert.deepEqual(people.workers, []);
  assert.deepEqual(people.candidates, [{ candidateId: 'c1', name: 'Pedro', email: 'p@mail.com', applicantStatus: 'InProgress' }]);
});

test('ids outside the request are reported, case-insensitive', () => {
  const people = mergeRequestPeople([worker(ANA, 'Ana', 3)], []);
  assert.deepEqual(unknownWorkerIds(people, [ANA.toUpperCase(), LUIS]), [LUIS]);
});

test('a worker has a document when the same section has the same cleaned description', () => {
  const current = detail({
    certificates: [{ fileName: 'Certificate_1.pdf', description: 'WHMIS' }],
    licenses: [{ license: { fileName: 'License_1.pdf', description: 'Forklift' } }]
  });
  assert.equal(hasWorkerDocument(current, 'certificate', 'whmis!'), true);
  assert.equal(hasWorkerDocument(current, 'license', 'Forklift'), true);
  assert.equal(hasWorkerDocument(current, 'other', 'WHMIS'), false);
  assert.equal(hasWorkerDocument(current, 'certificate', 'First Aid'), false);
});

test('missing files are reported by path', () => {
  assert.deepEqual(missingFiles([{ filePath: 'Z:/nope/whmis.pdf', kind: 'certificate' }]), ['Z:/nope/whmis.pdf']);
});
