import type { McpServer } from '@modelcontextprotocol/sdk/server/mcp.js';
import { z } from 'zod';
import { blankToUndefined, digitsOnly, isBlank, tryNormalizePhone } from '../api/lookupRules.js';
import type { AgencyRequestListModel, CatalogItem, ProvinceModel } from '../models/apiModels.js';
import { jsonResult, type Services } from './services.js';

const pickCatalogItem = ({ id, value }: CatalogItem): CatalogItem => ({ id, value });

const pickProvince = ({ id, value, code }: ProvinceModel): ProvinceModel => ({ id, value, code });

const pickRequest = (request: AgencyRequestListModel): AgencyRequestListModel => ({
  id: request.id,
  agencyId: request.agencyId,
  numberId: request.numberId,
  jobTitle: request.jobTitle,
  companyFullName: request.companyFullName,
  address: request.address,
  city: request.city,
  provinceName: request.provinceName,
  postalCode: request.postalCode,
  requestStatus: request.requestStatus,
  workersQuantity: request.workersQuantity,
  workersQuantityWorking: request.workersQuantityWorking
});

export function registerLookupTools(server: McpServer, { api, catalog }: Services): void {
  server.registerTool('find_request', {
    description: 'Finds a Sigook request (job order) of the current agency by its number, e.g. 2549. Returns id, job title, company, location and status. The id is what apply_candidate_to_request and preview_invitations need.',
    inputSchema: { numberId: z.number().int().describe('Request number as shown in Sigook (NumberId).') }
  }, async ({ numberId }, { signal }) => {
    const page = await api.getRequests(numberId, 5, signal);
    const match = page.items.find(request => request.numberId === numberId);
    return jsonResult(match ? { found: true, numberId, request: pickRequest(match) } : { found: false, numberId });
  });

  server.registerTool('resolve_city', {
    description: 'Resolves a city name plus province/state into a Sigook city. Country is CA or USA. The state can be a code (PA) or a name (Pennsylvania). Returns the best match and, when ambiguous, the closest alternatives.',
    inputSchema: {
      city: z.string().describe('City name, e.g. Philadelphia.'),
      provinceOrState: z.string().describe('Province or state code or name, e.g. PA, ON, Ontario.'),
      countryCode: z.string().nullish().default('USA').describe('CA or USA. Default USA.')
    }
  }, async ({ city, provinceOrState, countryCode }) => {
    const resolution = await catalog.resolveCity(city, provinceOrState, countryCode ?? 'USA');
    if (resolution.city) {
      const { id, value } = resolution.city;
      return jsonResult({ found: true, city: { id, value, province: pickProvince(resolution.province!) } });
    }
    return jsonResult({
      found: false,
      reason: resolution.error,
      province: resolution.province && pickProvince(resolution.province),
      provinces: resolution.provinces,
      alternatives: resolution.alternatives
    });
  });

  server.registerTool('resolve_cities', {
    description: 'Resolves several city names of one country into Sigook cities in one call, e.g. the request city plus its nearby cities before preview_invitations. Returns the ids of the cities found and, for each one not found, the reason and the closest alternatives.',
    inputSchema: {
      cities: z.array(z.object({
        city: z.string().describe('City name, e.g. Mississauga.'),
        provinceOrState: z.string().describe('Province or state code or name, e.g. ON, PA.')
      })).min(1).max(30),
      countryCode: z.enum(['CA', 'USA']).describe('Country of every city.')
    }
  }, async ({ cities, countryCode }) => {
    const resolutions = await Promise.all(cities.map(async input => ({ input, resolution: await catalog.resolveCity(input.city, input.provinceOrState, countryCode) })));
    return jsonResult({
      resolved: resolutions
        .filter(({ resolution }) => resolution.city)
        .map(({ resolution }) => ({ id: resolution.city!.id, value: resolution.city!.value, province: resolution.province!.code })),
      unresolved: resolutions
        .filter(({ resolution }) => !resolution.city)
        .map(({ input, resolution }) => ({ ...input, reason: resolution.error, alternatives: resolution.alternatives }))
    });
  });

  server.registerTool('list_sources', {
    description: 'Lists the candidate sources configured in Sigook (ZipRecruiter, Indeed, Other...). Use the id as sourceId in create_candidate.'
  }, async ({ signal }) => jsonResult((await api.getSources(signal)).map(pickCatalogItem)));

  server.registerTool('list_genders', {
    description: 'Lists the gender catalog of Sigook. Use the id as genderId in create_candidate.'
  }, async ({ signal }) => jsonResult((await api.getGenders(signal)).map(pickCatalogItem)));

  server.registerTool('list_skills', {
    description: 'Lists the skill vocabulary Sigook already uses (worker skill catalog). Prefer these names when extracting skills from a resume so candidates stay searchable; the API still accepts new skills.'
  }, async ({ signal }) => {
    const skills = await api.getSkills(signal);
    return jsonResult(skills.map(item => item.skill).filter(skill => !isBlank(skill)).sort());
  });

  server.registerTool('find_candidates', {
    description: 'Searches existing candidates of the current agency by name and/or phone. Use it before create_candidate to detect duplicates. Phone must be in Sigook format (### ###-####); use normalize_phone first.',
    inputSchema: {
      name: z.string().nullish().describe('Full or partial name.'),
      phone: z.string().nullish().describe('Phone in Sigook format ### ###-####.')
    }
  }, async ({ name, phone }, { signal }) => {
    if (isBlank(name) && isBlank(phone)) return jsonResult({ error: 'Provide name or phone.' });
    const page = await api.getCandidates(name, phone, 10, signal);
    return jsonResult({
      totalItems: page.totalItems,
      candidates: page.items.map(candidate => ({
        id: candidate.id,
        name: candidate.name,
        email: candidate.email,
        phones: candidate.phoneNumbers?.map(item => item.phoneNumber),
        city: candidate.city,
        source: candidate.source,
        recruiter: candidate.recruiter,
        createdAt: candidate.createdAt,
        dnu: candidate.dnu,
        requests: candidate.requests?.map(item => item.value)
      }))
    });
  });

  server.registerTool('find_workers', {
    description: 'Searches workers of the current agency by name, phone or worker number. Returns workerProfileId, the id that add_worker_document needs. Phone must be in Sigook format (### ###-####); use normalize_phone first.',
    inputSchema: {
      name: z.string().nullish().describe('Full or partial name.'),
      phone: z.string().nullish().describe('Phone in Sigook format ### ###-####.'),
      numberId: z.number().int().nullish().describe('Worker number as shown in Sigook (NumberId).')
    }
  }, async ({ name, phone, numberId }, { signal }) => {
    if (isBlank(name) && isBlank(phone) && !numberId) return jsonResult({ error: 'Provide name, phone or numberId.' });
    const page = await api.getWorkers({ fullName: blankToUndefined(name), phone: blankToUndefined(phone), numberId }, 10, signal);
    return jsonResult({
      totalItems: page.totalItems,
      workers: page.items.map(worker => ({
        workerProfileId: worker.id,
        numberId: worker.numberId,
        name: worker.fullName,
        email: worker.email,
        mobileNumber: worker.mobileNumber,
        approvedToWork: worker.approvedToWork,
        dnu: worker.dnu
      }))
    });
  });

  server.registerTool('list_identification_types', {
    description: 'Lists the identification types of Sigook (passport, PR card, driver license, SIN/SSN...). Use the id as identificationTypeId in add_worker_document with kind identification.'
  }, async ({ signal }) => jsonResult((await api.getIdentificationTypes(signal)).map(({ id, value }) => ({ id, value }))));

  server.registerTool('normalize_phone', {
    description: "Converts any North American phone string (e.g. '+1 4452510680', '(445) 251-0680') into the format Sigook requires: ### ###-####. Returns an error when the number does not have 10 digits.",
    inputSchema: { phone: z.string().describe('Raw phone number.') }
  }, async ({ phone }) => {
    const normalized = tryNormalizePhone(phone);
    return jsonResult(normalized
      ? { ok: true, input: phone, phone: normalized }
      : { ok: false, input: phone, error: `Expected 10 digits, got ${digitsOnly(phone).length}.` });
  });
}
