import type { McpServer } from '@modelcontextprotocol/sdk/server/mcp.js';
import { z } from 'zod';
import type { InvitationRecipientModel, RequestInvitationPreviewModel } from '../models/apiModels.js';
import { jsonResult, type Services } from './services.js';

const MAX_CITIES = 30;

const pickRecipient = ({ name, email, city, skills }: InvitationRecipientModel) => ({ name, email, city, skills });

export function summarizePreview(preview: RequestInvitationPreviewModel) {
  const cities = new Map<string, { city: string; workers: number; candidates: number }>(
    preview.cities.map(city => [city, { city, workers: 0, candidates: 0 }]));
  for (const worker of preview.workers) {
    const entry = cities.get(worker.city ?? '');
    if (entry) entry.workers++;
  }
  for (const candidate of preview.candidates) {
    const entry = cities.get(candidate.city ?? '');
    if (entry) entry.candidates++;
  }
  return {
    requestId: preview.requestId,
    numberId: preview.numberId,
    jobTitle: preview.jobTitle,
    jobPosition: preview.jobPosition,
    requestCity: preview.requestCity,
    requestProvince: preview.requestProvince,
    skillTerms: preview.skillTerms,
    canBeSent: preview.canBeSent,
    warnings: preview.warnings,
    totals: { workers: preview.workers.length, candidates: preview.candidates.length },
    byCity: [...cities.values()],
    workers: preview.workers.map(pickRecipient),
    candidates: preview.candidates.map(pickRecipient)
  };
}

const cityIdsSchema = z.array(z.guid()).max(MAX_CITIES)
  .describe(`City ids from resolve_cities, request city included. Up to ${MAX_CITIES}. Empty = only the request city.`);

export function registerInvitationTools(server: McpServer, { api }: Services): void {
  server.registerTool('preview_invitations', {
    description: 'Lists who would receive the job invitation email of a request: workers and candidates of the agency that live in one of the given cities and have at least one skill matching the request job title or job position (catalog aliases included). Also returns the request city and province, the skill terms used, counts per city and warnings (already sent in the last days, no rates, nobody matches). Read-only: sends nothing. Call it with empty cityIds first to learn the request location (get_instructions send-invitations).',
    inputSchema: {
      requestId: z.guid().describe('Request id from find_request.'),
      cityIds: cityIdsSchema
    }
  }, async ({ requestId, cityIds }, { signal }) => {
    const result = await api.previewInvitations(requestId, { cityIds }, signal);
    return jsonResult(result.success
      ? { success: true, preview: summarizePreview(result.value) }
      : { success: false, statusCode: result.statusCode, error: result.error });
  });

  server.registerTool('send_invitations', {
    description: 'Queues the job invitation email of a request for the same workers and candidates preview_invitations returns with these cityIds; the recruitment team gets a Teams message when it finishes. Sends real emails and blocks a new invitation of the request for some days: only call it after the user confirmed the preview.',
    inputSchema: {
      requestId: z.guid().describe('Request id from find_request.'),
      cityIds: cityIdsSchema
    }
  }, async ({ requestId, cityIds }, { signal }) => {
    const result = await api.sendInvitations(requestId, { cityIds }, signal);
    return jsonResult(result.success
      ? { success: true, queued: true }
      : { success: false, statusCode: result.statusCode, error: result.error });
  });
}
