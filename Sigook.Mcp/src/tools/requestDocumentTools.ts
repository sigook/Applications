import { existsSync } from 'node:fs';
import type { McpServer } from '@modelcontextprotocol/sdk/server/mcp.js';
import { z } from 'zod';
import type { SigookApi } from '../api/sigookApi.js';
import type { AgencyWorkerRequestModel, PaginatedList, RequestApplicantDetailModel } from '../models/apiModels.js';
import { runGrouped } from './batchRunner.js';
import { jsonResult, type Services } from './services.js';
import { hasWorkerDocument, uploadWorkerDocument, workerDocumentDescription } from './workerDocumentTools.js';

export const REQUEST_DOCUMENT_KINDS = ['certificate', 'license', 'other'] as const;

export type RequestDocumentKind = typeof REQUEST_DOCUMENT_KINDS[number];

export interface RequestDocument {
  filePath: string;
  kind: RequestDocumentKind;
  description?: string | null;
  number?: string | null;
  issued?: string | null;
  expires?: string | null;
}

export interface RequestWorker {
  workerProfileId: string;
  name: string;
  email?: string | null;
  onRequest: string[];
}

export interface SkippedCandidate {
  candidateId: string;
  name: string;
  email?: string | null;
  applicantStatus: string;
}

export interface RequestPeople {
  workers: RequestWorker[];
  candidates: SkippedCandidate[];
}

const PAGE_SIZE = 100;
const CONCURRENCY = 4;

const WORKER_STATUS: Record<number, string> = { 2: 'Rejected', 3: 'Booked', 4: 'Finished' };
const APPLICANT_STATUS: Record<number, string> = { 1: 'Pending', 2: 'InProgress', 3: 'Confirmed', 4: 'Cancelled' };

const workerLabel = (status: number) => `Worker ${WORKER_STATUS[status] ?? status}`;
const applicantLabel = (status: number) => `Applicant ${APPLICANT_STATUS[status] ?? status}`;

export function mergeRequestPeople(workers: AgencyWorkerRequestModel[], applicants: RequestApplicantDetailModel[]): RequestPeople {
  const byProfile = new Map<string, RequestWorker>();
  const add = (workerProfileId: string, name: string, email: string | null | undefined, label: string) => {
    const existing = byProfile.get(workerProfileId);
    if (existing) {
      if (!existing.onRequest.includes(label)) existing.onRequest.push(label);
      return;
    }
    byProfile.set(workerProfileId, { workerProfileId, name, email, onRequest: [label] });
  };
  workers.forEach(worker => add(worker.workerProfileId, worker.name, worker.email, workerLabel(worker.workerRequestStatus)));
  const candidates: SkippedCandidate[] = [];
  for (const applicant of applicants) {
    if (applicant.workerProfileId) add(applicant.workerProfileId, applicant.name, applicant.email, applicantLabel(applicant.status));
    else if (applicant.candidateId) candidates.push({ candidateId: applicant.candidateId, name: applicant.name, email: applicant.email, applicantStatus: APPLICANT_STATUS[applicant.status] ?? String(applicant.status) });
  }
  return { workers: [...byProfile.values()].sort((a, b) => a.name.localeCompare(b.name)), candidates };
}

async function fetchAll<T>(load: (pageIndex: number) => Promise<PaginatedList<T>>): Promise<T[]> {
  const first = await load(1);
  const items = [...first.items];
  for (let pageIndex = 2; pageIndex <= first.totalPages; pageIndex++) items.push(...(await load(pageIndex)).items);
  return items;
}

async function loadRequestPeople(api: SigookApi, requestId: string, signal?: AbortSignal): Promise<RequestPeople> {
  const [workers, applicants] = await Promise.all([
    fetchAll(pageIndex => api.getRequestWorkers(requestId, pageIndex, PAGE_SIZE, signal)),
    fetchAll(pageIndex => api.getRequestApplicants(requestId, pageIndex, PAGE_SIZE, signal))
  ]);
  return mergeRequestPeople(workers, applicants);
}

export const missingFiles = (documents: RequestDocument[]): string[] =>
  documents.map(document => document.filePath).filter(path => !existsSync(path));

export const unknownWorkerIds = (people: RequestPeople, workerProfileIds: string[]): string[] => {
  const known = new Set(people.workers.map(worker => worker.workerProfileId.toLowerCase()));
  return workerProfileIds.filter(id => !known.has(id.toLowerCase()));
};

const documentLabel = (document: RequestDocument) => workerDocumentDescription(document.kind, document.description);

const documentSchema = z.object({
  filePath: z.string().describe('Local file path (pdf, doc, docx, png, jpg, gif, xls, xlsx).'),
  kind: z.enum(REQUEST_DOCUMENT_KINDS).describe('Worker section: certificate, license or other.'),
  description: z.string().nullish().describe('Short label (letters, digits, spaces, - and _; max 20 chars), e.g. WHMIS. Used to detect workers that already have it.'),
  number: z.string().nullish().describe('license only: document number.'),
  issued: z.iso.date().nullish().describe('license only: issue date YYYY-MM-DD.'),
  expires: z.iso.date().nullish().describe('license only: expiry date YYYY-MM-DD.')
});

export function registerRequestDocumentTools(server: McpServer, { api }: Services): void {
  server.registerTool('preview_request_documents', {
    description: 'Read-only. Lists the workers of a request (assigned workers and applicants that are workers) and, for each document, which of them already have it. Candidate applicants are listed apart because documents only go to workers. Show the result to the user and get the list of workers to upload to before calling add_request_documents. Use find_request to get requestId.',
    inputSchema: {
      requestId: z.guid().describe('Request id from find_request.'),
      documents: z.array(documentSchema).min(1).max(10)
    }
  }, async ({ requestId, documents }, { signal }) => {
    const missing = missingFiles(documents);
    if (missing.length) return jsonResult({ success: false, error: `Files not found: ${missing.join(', ')}` });
    const people = await loadRequestPeople(api, requestId, signal);
    const workers = await runGrouped(people.workers, worker => worker.workerProfileId, CONCURRENCY, async worker => {
      const detail = await api.getWorkerDetail(worker.workerProfileId, signal);
      if (!detail.success) return { ...worker, error: detail.error };
      return { ...worker, alreadyHas: documents.filter(document => hasWorkerDocument(detail.value, document.kind, document.description)).map(documentLabel) };
    });
    return jsonResult({
      success: true,
      requestId,
      documents: documents.map(document => ({ filePath: document.filePath, kind: document.kind, description: documentLabel(document) })),
      workers,
      candidatesSkipped: people.candidates
    });
  });

  server.registerTool('add_request_documents', {
    description: 'Uploads documents to the workers of a request the user confirmed after preview_request_documents. Pass exactly the workerProfileIds the user approved; ids that are not workers of the request make the whole call fail. A worker that already has a document with the same kind and description is skipped.',
    inputSchema: {
      requestId: z.guid().describe('Request id from find_request.'),
      documents: z.array(documentSchema).min(1).max(10),
      workerProfileIds: z.array(z.guid()).min(1).describe('Workers the user confirmed, from preview_request_documents.')
    }
  }, async ({ requestId, documents, workerProfileIds }, { signal }) => {
    const missing = missingFiles(documents);
    if (missing.length) return jsonResult({ success: false, error: `Files not found: ${missing.join(', ')}` });
    const people = await loadRequestPeople(api, requestId, signal);
    const unknown = unknownWorkerIds(people, workerProfileIds);
    if (unknown.length) return jsonResult({ success: false, error: `Not workers of this request: ${unknown.join(', ')}. Run preview_request_documents again.` });
    const names = new Map(people.workers.map(worker => [worker.workerProfileId.toLowerCase(), worker.name]));
    const ids = [...new Set(workerProfileIds.map(id => id.toLowerCase()))];
    const results = await runGrouped(ids, id => id, CONCURRENCY, async workerProfileId => {
      const outcomes: { document: string; status: 'uploaded' | 'skipped' | 'failed'; error?: string }[] = [];
      for (const document of documents) {
        const label = documentLabel(document);
        const detail = await api.getWorkerDetail(workerProfileId, signal);
        if (!detail.success) {
          outcomes.push({ document: label, status: 'failed', error: detail.error });
          continue;
        }
        if (hasWorkerDocument(detail.value, document.kind, document.description)) {
          outcomes.push({ document: label, status: 'skipped' });
          continue;
        }
        const upload = await uploadWorkerDocument(api, workerProfileId, detail.value, { ...document, replace: false }, signal);
        outcomes.push(upload.success ? { document: label, status: 'uploaded' } : { document: label, status: 'failed', error: upload.error });
      }
      return { workerProfileId, name: names.get(workerProfileId), outcomes };
    });
    const count = (status: string) => results.flatMap(result => result.outcomes).filter(outcome => outcome.status === status).length;
    return jsonResult({ success: true, uploaded: count('uploaded'), skipped: count('skipped'), failed: count('failed'), workers: results });
  });
}
