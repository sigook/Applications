import { CatalogItem, City } from '@/shared/types/common';

// Candidate item returned by GET /api/agency/recruiting/candidates.
// Mirrors backend CandidateListModel (Covenant.Common.Models.Candidates).
export interface Candidate {
  id: string;
  agencyId: string;
  name: string;
  email?: string;
  address?: string;
  postalCode?: string;
  city?: string;
  province?: string;
  residencyStatus?: string;
  phoneNumbers: CandidatePhoneNumberModel[];
  skills: CandidateSkillModel[];
  requests?: { id: string; value: string }[];
  recruiter?: string;
  createdAt: string;
  hasVehicle: boolean;
  hasDocuments: boolean;
  notesCount: number;
  dnu: boolean;
  source?: string;
  sourceId?: string | null;
}

// Candidate returned by GET /api/agency/recruiting/candidates/{id}.
// Mirrors backend CandidateDetailModel (Covenant.Common.Models.Candidates).
export interface CandidateDetail {
  id: string;
  numberId: number;
  name: string;
  email?: string;
  address?: string;
  postalCode?: string;
  city?: City | null;
  gender?: CatalogItem | null;
  hasVehicle: boolean;
  residencyStatus?: string;
  sourceId?: string | null;
  dnu: boolean;
  phoneNumbers: CandidatePhoneNumberModel[];
}

// Document attached to a candidate. Mirrors backend CovenantFileModel.
export interface CandidateDocument {
  id: string;
  pathFile?: string;
  fileName: string;
  description?: string;
  canDownload: boolean;
}

// Payload for POST /api/agency/recruiting/candidates/{id}/Documents. The id/pathFile/canDownload
// fields are populated server-side after upload, so only fileName/description are sent.
export interface CreateCandidateDocumentPayload {
  fileName: string;
  description?: string;
}

export interface CandidateFilter {
  page: number;
  pageSize: number;
  searchTerm?: string;
  sortBy?: string;
  sortDesc?: boolean;
  recruiterId?: string | null;
  status?: string | null;
}

// Filter for GET /api/agency/recruiting/candidates. Mirrors backend GetCandidatesFilter.
export interface AgencyCandidateFilter {
  agencyIds?: string;
  pageIndex?: number;
  pageSize?: number;
  isDescending?: boolean;
  sortBy?: number;
  name?: string;
  phone?: string;
  address?: string;
  skills?: string;
  numberId?: number | string;
  createdAtFrom?: string | null;
  createdAtTo?: string | null;
  recruiter?: string;
  statuses?: string[];
  sources?: string[];
  resumeOnly?: boolean;
}

// Body for POST/PUT /api/agency/recruiting/candidates. Mirrors backend CandidateCreateModel.
export interface CreateCandidateModel {
  name: string;
  email?: string | null;
  address?: string | null;
  postalCode?: string | null;
  city?: City | null;
  gender?: { id: string; value?: string } | null;
  hasVehicle: boolean;
  residencyStatus?: string | null;
  sourceId?: string | null;
  dnu?: boolean;
  phoneNumbers?: CandidatePhoneNumberModel[];
  skills?: CandidateSkillModel[];
  fileName?: string | null;
  agencyId?: string | null;
}

// Phone number payload for POST /api/agency/recruiting/candidates/{id}/PhoneNumbers.
// Mirrors backend PhoneNumberModel.
export interface CandidatePhoneNumberModel {
  id?: string;
  phoneNumber: string;
}

// Skill payload for POST /api/agency/recruiting/candidates/{id}/Skills.
// Mirrors backend SkillModel.
export interface CandidateSkillModel {
  id?: string | null;
  skill: string;
}
