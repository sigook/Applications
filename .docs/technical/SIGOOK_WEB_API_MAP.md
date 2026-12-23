# Sigook.Web API Map

Maps every API module (one `api.ts` per feature under `src/modules/{portal}/{menu}/{feature}/`, plus the cross-portal ones in `src/shared/api/` and `src/app/security/authApi.ts`) to its backend endpoints, request/response types and Pinia integrations. Section numbers are stable and referenced from other docs. The backend contract itself (every route, schema and status code) is `openapi.json` in this folder; this map adds the frontend side.

**Key Patterns (stated once, apply everywhere):**
- API functions are plain TypeScript functions — components import and call them directly; there are no store dispatches for HTTP.
- All HTTP calls go through the `api` wrapper object from `@/app/security/apiService` (`api.get/post/put/patch/del`), which returns `response.data` directly. The raw axios instance handles auth headers and the 401 silent-refresh retry.
- Request/response types live next to their API module (`types.ts` in the same feature folder) or in `src/shared/*/types.ts` when two portals share them.
- Pinia stores (`src/app/stores/{app,security}.ts` and one `store.ts` per portal module) hold list **filters** and auth only — never API response data.
- List endpoints return `PaginatedList<T>`; filters are passed as `params: { ...filter }` (qs-serialized).
- File uploads use `FormData` + `multipart/form-data`; PDF/Excel downloads use `responseType: 'blob'`.
- Backend is Covenant.Api (.NET 10). Agency endpoints use lowercase module bases: `/api/agency/recruiting/requests`, `/api/agency/recruiting/clients`, `/api/agency/recruiting/...`, `/api/agency/sales/...`, `/api/agency/accounting/...`.

---

## 1. Account — `src/shared/api/accountApi.ts`
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `changeEmail(model)` | POST | `/api/account/ChangeEmail` | `ChangeEmailRequest` | `void` | |
| `getAccount()` | GET | `/api/account` | — | `AccountResponse` | Caller's email + `Users.Name` (email when empty); account forms and sidebar user label |
| `deactivateAccount()` | PATCH | `/identity` | — | `void` | Account deactivation |

**Types:** `ChangeEmailRequest`, `AccountResponse` (`src/shared/types/security`)

---

## 2. Agency profile & agencies — `src/modules/agency/profile/api.ts` (profile, personnel, locations, attendance) + `src/modules/agency/sales/agencies/api.ts` (agencies CRUD)
Agency profile, personnel and the agencies of the agency filter.

Every agency endpoint accepts `?agencyIds=` (repeatable) to restrict lists to some of the caller's agencies (default: all of them) and `?agencyId=` to pick the single agency of the Agency Profile endpoints (default: first claim). Ids outside the caller's `agencyId` claims are ignored.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyProfile(agencyId?)` | GET | `/api/agency/profile` | `agencyId` (params) | `AgencyDetail` | Agency picked in the Profile "Switch agency" dropdown (default: first claim) |
| `updateAgencyProfile(agencyId, agency)` | PUT | `/api/agency/profile` | `AgencyDetail` + `agencyId` (params) | `void` | Business edit modal / Contacts tab |
| `getAgency(id)` | GET | `/api/agency/sales/agencies/{id}` | — | `AgencyDetail` | |
| `getAgenciesList(filter)` | GET | `/api/agency/sales/agencies` | `AgencyListFilter` (params) | `PaginatedList<AgencyListItem>` | |
| `createAgency(model)` | POST | `/api/agency/sales/agencies` | `CreateAgencyModel` | `{ id: string }` | |
| `getAgencyPersonnel(agencyIds?)` | GET | `/api/agency/profile/personnel` | `agencyIds` (params, `AgencyFilter` of the Users grid; default all the caller's agencies) | `AgencyPersonnelListItem[]` | Back-office users; `id` is the staff user id (`User.Id`), also used by `{id}` below; `role` is read from the identity database and is null if that read fails; `agencyIds`/`agencies` = the user's memberships among the caller's agencies |
| `createAgencyPersonnel(model)` | POST | `/api/agency/profile/personnel` | `AgencyPersonnelCreateModel` | `void` | `agencyIds` = agencies to join |
| `updateAgencyPersonnel(id, model)` | PUT | `/api/agency/profile/personnel/{id}` | `AgencyPersonnelCreateModel` | `void` | Name, email, role and agencies. Policy `Admin` |
| `getAssignableRoles()` | GET | `/api/agency/profile/personnel/Roles` | — | `string[]` | Roles current user may assign |
| `deleteAgencyPersonnel(id)` | DELETE | `/api/agency/profile/personnel/{id}` | — | `void` | Removes the user from every agency of the caller; deletes the user when no other agency remains |
| `getAgencyLocations(agencyId)` | GET | `/api/agency/profile/locations` | — | `AgencyLocationDetail[]` | |
| `createAgencyLocation(agencyId, model)` | POST | `/api/agency/profile/locations` | `AgencyLocationDetail` | `{ id: string }` | |
| `updateAgencyLocation(agencyId, id, model)` | PUT | `/api/agency/profile/locations/{id}` | `AgencyLocationDetail` | `void` | |
| `deleteAgencyLocation(agencyId, id)` | DELETE | `/api/agency/profile/locations/{id}` | — | `void` | |
| `getAccessibleAgencies()` | GET | `/api/agency/profile/agencies` | — | `AgencyOption[]` | Agencies of the caller's `agencyId` claims (id, name), sorted by name. Feeds `AgencyFilter` and the Bulk Data agency picker |
| `getAttendanceToday()` | GET | `/api/agency/profile/attendance/today` | `timeZone` (params, device IANA zone) | `UserAttendanceToday` | Current user's clock state today (sidebar button) |
| `toggleAttendance()` | POST | `/api/agency/profile/attendance` | `timeZone` (params, device IANA zone) | `UserAttendanceToday` | Clock in, or out when today is open |
| `getAttendancesTodayForUsers(agencyIds?)` | GET | `/api/agency/profile/attendance/today/users` | `timeZone` (params, device IANA zone) | `UserAttendanceToday[]` | "Today" column of the Users grid. Policy `Admin` |
| `getAttendanceReport(agencyIds, filter)` | GET | `/api/agency/profile/attendance/report` | `UserAttendanceReportFilter` (params) | `UserAttendanceReport` | Per-day hours + totals. Policy `Admin` |
| `downloadAttendanceReport(agencyIds, filter)` | GET | `/api/agency/profile/attendance/report/file` | `UserAttendanceReportFilter` (params) | `Blob` | Excel. Policy `Admin` |
| `updateAttendance(id, model)` | PUT | `/api/agency/profile/attendance/{id}` | `UpdateUserAttendanceModel` | `void` | Admin punch correction |

**Types:** `AgencyDetail`, `AgencyListFilter`, `AgencyListItem`, `AgencyLocationDetail`, `AgencyPersonnelCreateModel`, `AgencyPersonnelListItem`, `CreateAgencyModel`, `AgencyOption`, `AttendanceStatus`, `UserAttendance*`, `UpdateUserAttendanceModel` (the feature's `types.ts`)

**Pinia:** `useAgencyStore` holds `agency` + `agencyListFilter`; `agencies` (loaded by `SidebarLogged`) for the agency filter.

**Agency filter:** `modules/agency/shared/AgencyFilter.vue` (dropdown "All agencies" / "N of M agencies" with one switch per agency plus "All agencies"; hidden when the user has one agency) sits in the `#filters` slot of the top-level agency grids (Requests, Clients, Workers, Candidates, Invoices, Pay Stubs, Subcontractors, Payment and Hours Worked reports, Sub-agencies) and in `RequestGroupsToolbar` (Applicants, Runners). It writes `agencyIds` into the grid params as a comma-separated string: `undefined` = all, `''` = none. The state lives in the grid params only (no localStorage); a page refresh resets it to all agencies.

**Agency flag:** `modules/agency/shared/AgencyBadge.vue` (prop `agencyId`) is a `.request-flag` like ASAP/DH: the agency code (`agencyCode()`: initials, or the first three letters of a one-word name) on a per-agency color: brand colors when the name contains Covenant (`.request-flag--agency-covenant`, green `$covenant-green`) or Sigook (`.request-flag--agency-sigook`, blue `$primary`), otherwise `.request-flag--agency-0..5` in `base.scss` by position in the `agencies` store, full name in a tooltip. It sits before the row name in the same grids (Clients, Workers, Candidates, Requests, Invoices, Pay Stubs), next to ASAP/DH on the `RequestGroup` header (Applicants, Runners) and the Weekly Board cards, and in front of each agency in `AgencyFilter` as the legend; the Client, Request and Worker detail headers show the full name as a chip. Names come from the `agencies` store through `useAgencyName()`, so the models only carry `agencyId`. Hidden when the user has one agency.

---

## 3. Candidates — `src/modules/agency/recruiting/candidates/api.ts`
Candidate pool (recruitment funnel before conversion to Worker).

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyCandidates(filter)` | GET | `/api/agency/recruiting/candidates` | `AgencyCandidateFilter` (params) | `PaginatedList<Candidate>` | |
| `getAgencyCandidate(id)` | GET | `/api/agency/recruiting/candidates/{id}` | — | `Candidate` | |
| `createAgencyCandidate(model, resume?)` | POST | `/api/agency/recruiting/candidates` | `CreateCandidateModel` (multipart: `data` + resume file) | `{ id: string }` | `agencyId` = agency picked in the form (shown with 2+ agencies); must be one of the caller's agencies, default agency when absent |
| `updateAgencyCandidate(id, model)` | PUT | `/api/agency/recruiting/candidates/{id}` | `CreateCandidateModel` | `void` | |
| `deleteAgencyCandidate(id)` | DELETE | `/api/agency/recruiting/candidates/{id}` | — | `void` | |
| `updateAgencyCandidateRecruiter(id)` | PUT | `/api/agency/recruiting/candidates/{id}/Recruiter` | null | `void` | Assign recruiter |
| `convertCandidateToWorker(id)` | POST | `/api/agency/recruiting/candidates/{id}/convert-to-worker` | — | `{ id: string }` | Promote to worker |
| `addCandidatePhoneNumber(id, model)` | POST | `/api/agency/recruiting/candidates/{id}/PhoneNumbers` | `CandidatePhoneNumberModel` | `{ id: string }` | |
| `deleteCandidatePhoneNumber(id, numberId)` | DELETE | `/api/agency/recruiting/candidates/{id}/PhoneNumbers/{numberId}` | — | `void` | |
| `addCandidateSkill(id, model)` | POST | `/api/agency/recruiting/candidates/{id}/Skills` | `CandidateSkillModel` | `{ id: string }` | |
| `deleteCandidateSkill(id, skillId)` | DELETE | `/api/agency/recruiting/candidates/{id}/Skills/{skillId}` | — | `void` | |
| `getCandidateDocuments(id)` | GET | `/api/agency/recruiting/candidates/{id}/Documents` | — | `PaginatedList<CandidateDocument>` | |
| `addCandidateDocument(id, model, file)` | POST | `/api/agency/recruiting/candidates/{id}/Documents` | `CreateCandidateDocumentPayload` (multipart: `data` + file) | `string` (document id) | Callers refetch the list |
| `deleteCandidateDocument(id, docId)` | DELETE | `/api/agency/recruiting/candidates/{id}/Documents/{docId}` | — | `void` | |
| `bulkAgencyCandidates(agencyId, file)` | POST | `/api/agency/recruiting/candidates/bulk/{agencyId}` | FormData (multipart) | Blob | Excel import → error report |

**Types:** `Candidate`, `CandidateDocument`, `CreateCandidateDocumentPayload`, `AgencyCandidateFilter`, `CreateCandidateModel`, `CandidatePhoneNumberModel`, `CandidateSkillModel` (`src/modules/agency/recruiting/candidates/types`)

**Pinia:** `agencyCandidateFilter` in `useAgencyStore`.

---

## 4. Clients (agency view) — `src/modules/agency/recruiting/clients/api.ts` + `src/modules/agency/sales/clients/api.ts` (deals, interactions)
Agency-side management of client companies. Bases: `companyProfilesUrl = /api/agency/recruiting/clients`, list via `/api/agency/recruiting/clients`.

### Company CRUD
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `createAgencyCompany(company)` | POST | `/api/agency/recruiting/clients` | `Partial<CompanyProfileDetail>` | `{ id: string }` | |
| `getAgencyCompanies(filter)` | GET | `/api/agency/recruiting/clients` | `AgencyCompanyFilter` (params) | `PaginatedList<AgencyCompanyListItem>` | Recruiting-scoped list |
| `getAgencyCompany(id)` | GET | `/api/agency/recruiting/clients/{id}` | — | `AgencyCompanyProfileDetail` | `summary` = header counters (open/ASAP requests, workers assigned, roles, contacts, users, locations, documents, sales owner name) |
| `updateAgencyCompany(id, company)` | PUT | `/api/agency/recruiting/clients/{id}` | `Partial<CompanyProfileDetail>` | `void` | |
| `updateCompanyVaccinationRequired(id, model)` | PUT | `/api/agency/recruiting/clients/{id}/VaccinationRequired` | `VaccinationRequiredModel` | `void` | |
| `updateAgencyCompanyEmail(id, model)` | PUT | `/api/agency/recruiting/clients/{id}/Email` | `{ newEmail: string }` | `void` | |
| `updateAgencyCompanyProfileLogo(id, file)` | PUT | `/api/agency/recruiting/clients/{id}/Logo` | multipart: one part named with the generated blob name (`Logo_<guid>.ext`) | `void` | Replaces the logo and deletes the previous blob; called after create/update when a logo was picked |
| `getAgencyCompanyProfileWithRequests()` | GET | `/api/agency/recruiting/clients/company-with-requests` | — | `CompanyProfileListItem[]` | Companies + their requests |
| `getAgencyCompaniesList(searchTerm?)` | GET | `/api/agency/recruiting/clients/companies-list` | `searchTerm` (query, optional) | `CatalogItem[]` | Typeahead for the sales dashboard client pickers; every company of the agency, ordered by name, scoped to the caller's agency (**not** sales-scoped) |
| `bulkAgencyCompanies(agencyId, file)` | POST | `/api/agency/recruiting/clients/bulk/{agencyId}` | FormData (multipart) | Blob | Excel import |
| `getCompanyDeletionCheck(id)` | GET | `/api/agency/recruiting/clients/{id}/deletion-check` | — | `CompanyDeletionCheck` | **superadmin only**; lists the related records that block deletion |
| `deleteAgencyCompany(id)` | DELETE | `/api/agency/recruiting/clients/{id}` | — | `void` | **superadmin only**; 400 with the blocker detail when the company still has related records |

### Contact People
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyCompanyContactPerson(id)` | GET | `/api/agency/recruiting/clients/{id}/ContactPeople` | — | `AgencyCompanyContactPerson[]` | |
| `createAgencyCompanyContactPerson(id, model)` | POST | `/api/agency/recruiting/clients/{id}/ContactPeople` | `AgencyCompanyContactPerson` | `{ id: string }` | |
| `updateAgencyCompanyContactPerson(id, personId, model)` | PUT | `/api/agency/recruiting/clients/{id}/ContactPeople/{personId}` | `AgencyCompanyContactPerson` | `void` | |
| `deleteAgencyCompanyContactPerson(id, personId)` | DELETE | `/api/agency/recruiting/clients/{id}/ContactPeople/{personId}` | — | `void` | |

### Locations
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyCompanyLocation(id)` | GET | `/api/agency/recruiting/clients/{id}/Locations` | — | `AgencyCompanyLocationModel[]` | |
| `createAgencyCompanyLocation(id, model)` | POST | `/api/agency/recruiting/clients/{id}/Locations` | `AgencyCompanyLocationModel` | `{ id: string }` | |
| `updateAgencyCompanyLocation(id, locId, model)` | PUT | `/api/agency/recruiting/clients/{id}/Locations/{locId}` | `AgencyCompanyLocationModel` | `void` | |
| `deleteAgencyCompanyLocation(id, locId)` | DELETE | `/api/agency/recruiting/clients/{id}/Locations/{locId}` | — | `void` | |
| `updateAgencyCompanyContactInformation(id, model)` | PUT | `/api/agency/recruiting/clients/{id}/ContactInformation` | `Partial<CompanyProfileDetail>` | `void` | |

### Job Positions
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyCompanyJobPositions(id, filter)` | GET | `/api/agency/recruiting/clients/{id}/JobPositions` | `AgencyCompanyJobPositionFilter` (params: `role`, `sortBy` = `JobPositionSortBy`, `isDescending`, `pageIndex`, `pageSize`) | `PaginatedList<AgencyCompanyJobPosition>` | Roles grid of the client detail (server search/sort/pagination) |
| `getAgencyCompanyJobPositionsDropdown(id)` | GET | `/api/agency/recruiting/clients/{id}/JobPositions/Dropdown` | — | `AgencyCompanyJobPosition[]` | Every active role, ordered by name (CreateRequest after adding a role) |
| `getAgencyCompanyJobPositionById(profileId, id)` | GET | `/api/agency/recruiting/clients/{profileId}/jobpositions/{id}` | — | `AgencyCompanyJobPosition` | |
| `createAgencyCompanyJobPosition(id, model)` | POST | `/api/agency/recruiting/clients/{id}/JobPositions` | `AgencyCompanyJobPosition` | `{ id: string }` | |
| `updateAgencyCompanyJobPosition(profileId, id, model)` | PUT | `/api/agency/recruiting/clients/{profileId}/jobpositions/{id}` | `AgencyCompanyJobPosition` | `void` | |
| `deleteAgencyCompanyJobPosition(profileId, id)` | DELETE | `/api/agency/recruiting/clients/{profileId}/jobpositions/{id}` | — | `void` | |
| `createAgencyCompanyJobPositionWithoutRates(id, model)` | POST | `/api/agency/recruiting/clients/{id}/JobPositions/WithoutRates` | `CreateJobPositionModel` | `{ id }` | Non-admin creates a role (name, description, shift) without rates |

### Company Documents
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyCompanyDocument(id, pagination)` | GET | `/api/agency/recruiting/clients/{id}/Documents?PageSize={size}&PageIndex={page}` | — | `PaginatedList<CompanyProfileDocumentModel>` | |
| `createAgencyCompanyDocument(id, model, file)` | POST | `/api/agency/recruiting/clients/{id}/Documents` | `CompanyProfileDocumentModel` (multipart: `data` + file) | `string` (document id) | Callers refetch the list |
| `deleteAgencyCompanyDocument(id, docId)` | DELETE | `/api/agency/recruiting/clients/{id}/Documents/{docId}` | — | `void` | |

### Invoice Notes & Recipients
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getInvoiceNotes(id)` | GET | `/api/agency/recruiting/clients/{id}/InvoiceNotes` | — | `InvoiceNotesModel` | Invoice footer text |
| `postInvoiceNotes(id, model)` | PUT | `/api/agency/recruiting/clients/{id}/InvoiceNotes` | `InvoiceNotesModel` | `void` | |
| `getCompanyInvoiceRecipients(id)` | GET | `/api/agency/recruiting/clients/{id}/InvoiceRecipients` | — | `InvoiceRecipientModel[]` | Email CCs for invoices |
| `postCompanyInvoiceRecipient(id, model)` | POST | `/api/agency/recruiting/clients/{id}/InvoiceRecipients` | `InvoiceRecipientModel` | `{ id: string }` | |
| `deleteCompanyInvoiceRecipient(id, recipId)` | DELETE | `/api/agency/recruiting/clients/{id}/InvoiceRecipients/{recipId}` | — | `void` | |

### Company Settings
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `updatePermissionToSeeRequests(id, settings)` | PATCH | `/api/agency/recruiting/clients/{id}/RequiresPermissionToSeeRequests` | `CompanyProfileSettingsUpdate` | `void` | Restrict request visibility |
| `updatePaidHolidays(id, settings)` | PATCH | `/api/agency/recruiting/clients/{id}/PaidHolidays` | `CompanyProfileSettingsUpdate` | `void` | |
| `updateOvertime(id, settings)` | PATCH | `/api/agency/recruiting/clients/{id}/Overtime` | `CompanyProfileSettingsUpdate` | `void` | |
| `updatePaymentTerms(id, model)` | PATCH | `/api/agency/recruiting/clients/{id}/PaymentTerms` | `CompanyProfilePaymentTermsUpdate` | `void` | Days to pay an invoice (1–365); drives invoice due date / `Due` status |

### Company Users (Agency-Managed)
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCompanyUsers(id)` | GET | `/api/agency/recruiting/clients/{id}/Users` | — | `CompanyUserModel[]` | |
| `createCompanyProfileUser(id, user)` | POST | `/api/agency/recruiting/clients/{id}/Users` | `CreateCompanyUserModel` | `{ id: string }` | |
| `deleteCompanyProfileUser(id, userId)` | DELETE | `/api/agency/recruiting/clients/{id}/Users/{userId}` | — | `void` | |
| `updateCompanyProfileUser(id, userId, user)` | PUT | `/api/agency/recruiting/clients/{id}/Users/{userId}` | `CompanyUserModel` | `void` | Name, last name, position, mobile |
| `updateCompanyUserEmail(id, userId, model)` | PUT | `/api/agency/recruiting/clients/{id}/Users/{userId}/Email` | `{ newEmail: string }` | `void` | Login email of a company user |

### Interactions & Deals (sales)
Policy `Sales` (sales, admin, superadmin). Owner-scoped: a sales user lists, updates and deletes only the rows they own, `OwnerId` is forced server-side on create; admin/superadmin are unscoped and may pass `ownerId`. The client comes from the route — never from the body or the filter — and update/delete also check that the record belongs to that client (otherwise "not found").

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCompanyInteractions(profileId, filter)` | GET | `/api/agency/sales/clients/{profileId}/interactions` | `CompanyInteractionFilter` (params) | `PaginatedList<CompanyInteraction>` | Sort: `CreatedAt` / `Status` |
| `createCompanyInteraction(profileId, model)` | POST | `/api/agency/sales/clients/{profileId}/interactions` | `CreateCompanyInteractionModel` | `string` (id) | |
| `updateCompanyInteraction(profileId, id, model)` | PUT | `/api/agency/sales/clients/{profileId}/interactions/{id}` | `UpdateCompanyInteractionModel` | `void` | |
| `deleteCompanyInteraction(profileId, id)` | DELETE | `/api/agency/sales/clients/{profileId}/interactions/{id}` | — | `void` | |
| `getDeals(profileId, filter)` | GET | `/api/agency/sales/clients/{profileId}/deals` | `DealFilter` (params) | `PaginatedList<Deal>` | Sort: `Date` / `Value` / `Status` |
| `createDeal(profileId, model, file?)` | POST | `/api/agency/sales/clients/{profileId}/deals` | `CreateDealModel` (multipart: `data` + optional document) | `string` (id) | |
| `updateDeal(profileId, id, model, file?)` | PUT | `/api/agency/sales/clients/{profileId}/deals/{id}` | `UpdateDealModel` (multipart: `data` + optional document) | `void` | A new file replaces the current document and deletes the previous one |
| `deleteDeal(profileId, id)` | DELETE | `/api/agency/sales/clients/{profileId}/deals/{id}` | — | `void` | |

Backend: `Covenant.Api/Covenant.Api/Controllers/Agencies/Sales/Clients/{InteractionsController,DealsController}.cs` → `SalesService`; entities in ENTITIES_RELATIONSHIPS.md ("Sales entities"). The dashboard's cross-client "latest 6" lists come from the dashboard api (§18), not from here.

**UI:** the client detail's Interactions / Deals tabs (`sales/clients/components/CompanyInteractions.vue` / `CompanyDeals.vue`) — rendered only when the route is the sales view **and** the user has a sales-access role (`useModuleBase().isSalesView` + `useSalesAccess()`); delete is a row action behind a confirm dialog. Create/edit go through one modal per entity — `sales/clients/components/InteractionModal`, `DealModal` (and `sales/dashboard/components/ClientModal` for new clients) — each a plain `b-modal custom-content-class="card"` wrapping its form, emitting `saved` so the host reloads:

| Form | API functions | Notes |
|------|---------------|-------|
| `InteractionForm` | `createCompanyInteraction` / `updateCompanyInteraction` | Client picker via `getAgencyCompaniesList`; read-only when editing (the id comes from the record); preselected (`initialClient`) from a client's tab or `ClientInteractionsModal` |
| `DealForm` | `createDeal` / `updateDeal` | Same client picker rules; create is `multipart/form-data` with an optional document (`utils/multipart.ts` + `utils/fileNaming.ts`) |
| `ClientForm` | `createAgencyCompany` | Create-only; catalogs via `getIndustries` / `getCompanyStatus` (§13); ordinary company endpoint, so sales auto-assignment applies |

### Cross-Cutting
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `updateIsAsapRequests(model)` | PUT | `/api/agency/recruiting/requests/is-asap` | `UpdateIsAsapRequestsPayload` | `void` | Mark requests as ASAP |

**Types:** `AgencyCompanyFilter`, `AgencyCompanyListItem`, `AgencyCompanyContactPerson`, `AgencyCompanyLocationModel`, `AgencyCompanyJobPosition`, `VaccinationRequiredModel`, `InvoiceNotesModel`, `InvoiceRecipientModel`, `UpdateIsAsapRequestsPayload` (the feature's `types.ts`); `CompanyProfileDetail`, `AgencyCompanyProfileDetail`, `CompanyProfileSummary`, `CompanyProfileDocumentModel`, `CompanyProfileListItem`, `CompanyProfileSettingsUpdate`, `CompanyUserModel`, `CreateCompanyUserModel` (`src/shared/company-profile/types`, `src/shared/punch-card/types` and the feature's `types.ts`)

**Pinia:** `agencyCompanyProfileFilter` in `useAgencyStore`.

**Business Logic:**
- Job positions define roles + wage rates (AgencyRate vs WorkerRate markup); used when creating requests.
- Invoice recipients auto-CC company contacts when the agency emails invoices.

---

## 5. Invoices — `src/modules/agency/accounting/invoices/api.ts`
Agency → company billing.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyInvoices(filter)` | GET | `/api/agency/accounting/invoices` | `AgencyInvoiceFilter` (params) | `AgencyInvoiceListResponse` | Each row carries `pdfUrl` (1-hour read-only SAS) once its PDF exists, else `null` |
| `previewAgencyInvoice(payload)` | POST | `/api/agency/accounting/invoices/Preview` | `CreateAgencyInvoiceModel` | `InvoiceSummaryModel` | Preview before creation |
| `createAgencyInvoice(payload)` | POST | `/api/agency/accounting/invoices` | `CreateAgencyInvoiceModel` | `void` | |
| `deleteAgencyInvoice(payload)` | DELETE | `/api/agency/accounting/invoices/{invoiceId}` | `DeleteInvoicePayload` (in body via `data`) | `void` | |
| `downloadInvoicePdf(id)` | GET | `/api/agency/accounting/invoices/{id}/pdf` | — | Blob | Only when `pdfUrl` is `null`; renders and stores the PDF. With `pdfUrl` the page opens the URL directly |
| `regenerateInvoicePdf(id)` | POST | `/api/agency/accounting/invoices/{id}/pdf/regenerate` | — | Blob | "Regenerate PDF" (shown only when `pdfUrl` is set): discards the stored PDF and renders it again from current data |
| `getPayStubsByInvoice(id)` | GET | `/api/agency/accounting/invoices/{id}/paystubs` | — | `PayStubDeleteWarningItem[]` | Linked pay stubs (delete warning) |
| `sendInvoiceEmail(payload)` | POST | `/api/agency/accounting/invoices/{invoiceId}/email` | FormData (multipart) | `void` | Email invoice + attachments |
| `changeInvoiceStatus(id, payload)` | PUT | `/api/agency/accounting/invoices/{invoiceId}/status` | `ChangeInvoiceStatusModel` | `void` | Pending/Due → Paid (with optional `paidAt`, ISO instant of the picked day) or Paid → Pending; `Due` is job-only; backend records `UpdatedAt`/`UpdatedBy` |
| `updateInvoicePaidAt(id, payload)` | PUT | `/api/agency/accounting/invoices/{invoiceId}/paid-at` | `UpdateInvoicePaidAtModel` | `void` | Sets or corrects `PaidAt` of a `Paid` invoice (ISO instant of the picked day); backend records `UpdatedAt`/`UpdatedBy` |
| `downloadInvoicesPaymentsReport(filter)` | GET | `/api/agency/accounting/invoices/payments-report` | `AgencyInvoiceFilter` (params) | Blob | Payments follow-up Excel (B4 Tax, Amount, Net, Due Date, Due Days, Payment Date) |

**Types:** `AgencyInvoiceFilter` (incl. `statuses`), `AgencyInvoiceListResponse` (rows carry `paymentTermDays`, `dueDate`, `dueDays`, `paidAt`), `InvoiceStatus` enum + `INVOICE_STATUS_LABELS`/`INVOICE_STATUSES`/`invoiceStatusTagType`, `ChangeInvoiceStatusModel`, `UpdateInvoicePaidAtModel`, `InvoiceSummaryModel`, `CreateAgencyInvoiceModel`, `DeleteInvoicePayload`, `PayStubDeleteWarningItem`, `SendInvoiceEmailPayload` (the feature's `types.ts` + `src/shared/types/invoice`)

**Pinia:** `agencyInvoiceFilter` in `useAgencyStore`.

---

## 6. Notes — `src/modules/agency/shared/notes/api.ts`
Notes attached to Workers, Candidates, Companies, Requests and request workers. Every route hangs off the `/api/agency/...` module bases.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| **Worker Notes** | | | | | Read + Create only |
| `getWorkerProfileNotes(id, pagination)` | GET | `/api/agency/recruiting/workers/{id}/Notes?PageSize={size}&PageIndex={page}` | — | `PaginatedList<NoteItem>` | |
| `createWorkerProfileNote(id, model)` | POST | `/api/agency/recruiting/workers/{id}/Notes` | `NoteModel` | `CreateNoteResponse` | |
| **Candidate Notes** | | | | | |
| `getCandidateNotes(id, pagination)` | GET | `/api/agency/recruiting/candidates/{id}/Notes?PageSize={size}&PageIndex={page}` | — | `PaginatedList<NoteItem>` | |
| `createCandidateNote(id, model)` | POST | `/api/agency/recruiting/candidates/{id}/Notes` | `NoteModel` | `CreateNoteResponse` | |
| `deleteCandidateNote(id, noteId)` | DELETE | `/api/agency/recruiting/candidates/{id}/Notes/{noteId}` | — | `void` | |
| **Company Notes** | | | | | Full CRUD |
| `getAgencyCompanyNotes(id, pagination)` | GET | `/api/agency/recruiting/clients/{id}/Notes?PageSize={size}&PageIndex={page}` | — | `PaginatedList<NoteItem>` | |
| `createAgencyCompanyNote(id, model)` | POST | `/api/agency/recruiting/clients/{id}/Notes` | `NoteModel` | `CreateNoteResponse` | |
| `updateAgencyCompanyNote(id, noteId, model)` | PUT | `/api/agency/recruiting/clients/{id}/Notes/{noteId}` | `NoteModel` | `void` | |
| `deleteAgencyCompanyNote(id, noteId)` | DELETE | `/api/agency/recruiting/clients/{id}/Notes/{noteId}` | — | `void` | |
| **Request Notes** | | | | | Full CRUD |
| `getAgencyRequestNotes(id, pagination)` | GET | `/api/agency/recruiting/requests/{id}/Notes?PageSize={size}&PageIndex={page}` | — | `PaginatedList<NoteItem>` | |
| `createAgencyRequestNote(id, model)` | POST | `/api/agency/recruiting/requests/{id}/Notes` | `NoteModel` | `CreateNoteResponse` | |
| `updateAgencyRequestNote(id, noteId, model)` | PUT | `/api/agency/recruiting/requests/{id}/Notes/{noteId}` | `NoteModel` | `void` | |
| `deleteAgencyRequestNote(id, noteId)` | DELETE | `/api/agency/recruiting/requests/{id}/Notes/{noteId}` | — | `void` | |
| **Request → Worker Notes** | | | | | Full CRUD (nested) |
| `getAgencyRequestWorkerNotes(requestId, workerId, pagination)` | GET | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/Notes?PageSize={size}&PageIndex={page}` | — | `PaginatedList<NoteItem>` | |
| `createAgencyRequestWorkerNote(requestId, workerId, model)` | POST | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/Notes` | `NoteModel` | `CreateNoteResponse` | |
| `updateAgencyRequestWorkerNote(requestId, workerId, noteId, model)` | PUT | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/Notes/{noteId}` | `NoteModel` | `void` | |
| `deleteAgencyRequestWorkerNote(requestId, workerId, noteId)` | DELETE | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/Notes/{noteId}` | — | `void` | |

**Types:** `NoteModel`, `NoteItem`, `NotePagination`, `CreateNoteResponse` (the feature's `types.ts`)

---

## 7. Pay stubs — `src/modules/agency/accounting/paystubs/api.ts`
Pay stub generation and payroll administration.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyPayStubs(filter)` | GET | `/api/agency/accounting/paystubs` | `AgencyPayStubFilter` (params) | `PaginatedList<AgencyPayStubListItem>` | Each row carries `pdfUrl` (1-hour read-only SAS) once its PDF exists, else `null` |
| `downloadPayStubPdf(id)` | GET | `/api/agency/accounting/paystubs/{id}/pdf` | — | Blob | Only when `pdfUrl` is `null`; renders and stores the PDF. With `pdfUrl` the page opens the URL directly |
| `regeneratePayStubPdf(id)` | POST | `/api/agency/accounting/paystubs/{id}/pdf/regenerate` | — | Blob | "Regenerate PDF" (shown once the PDF exists): discards the stored PDF and renders it again from current data |
| `deleteAgencyPayStub(id)` | DELETE | `/api/agency/accounting/paystubs/{id}` | — | `void` | |
| `sendPayStubEmail(id)` | POST | `/api/agency/accounting/paystubs/{id}/email` | — | `void` | Email to worker |
| `sendPayStubEmailBulk(payStubIds)` | POST | `/api/agency/accounting/paystubs/email/bulk` | `{ payStubIds: string[] }` | `void` | Bulk email |
| `createAgencyPayStub(payload)` | POST | `/api/agency/accounting/paystubs` | `CreatePayStubPayload` | `void` | Manual creation |
| `getWorkersReadyForPayStub()` | GET | `/api/agency/accounting/paystubs/WorkersReadyForPayStub` | — | `WorkerReadyForPayStubModel[]` | Workers with approved timesheets |
| `generatePayStubs(workerIds)` | POST | `/api/agency/accounting/paystubs/generate` | `string[]` | `void` | Batch generate from timesheets |
| `getPayrollSubcontractors(filter)` | GET | `/api/agency/accounting/reports/subcontractors` | `SubcontractorPayrollFilter` (params) | `PaginatedList<PayrollSubContractorListItem>` | |
| `downloadSubcontractorReport(weekEnding)` | GET | `/api/agency/accounting/reports/subcontractors/file` | `weekEnding` (param) | Blob | Excel |
| `deleteSubcontractorReport(weekEnding)` | DELETE | `/api/agency/accounting/reports/subcontractors` | `weekEnding` (param) | `void` | Deletes the whole week; releases its timesheets |
| `getSkipPayrollNumbers(filter)` | GET | `/api/agency/accounting/paystubs/skip-payroll-number` | `{ searchTerm? }` (params) | `SkipPayrollNumberItem[]` | |
| `addSkipPayrollNumber(payload)` | POST | `/api/agency/accounting/paystubs/skip-payroll-number` | `CreateSkipPayrollNumberPayload` | `void` | |

**Types:** `AgencyPayStubFilter`, `AgencyPayStubListItem`, `CreatePayStubPayload`, `CreateSkipPayrollNumberPayload`, `PayrollSubContractorListItem`, `SkipPayrollNumberItem`, `SubcontractorPayrollFilter`, `WorkerReadyForPayStubModel` (the feature's `types.ts` + `src/shared/types/invoice`)

**Pinia:** `agencyPayStubFilter` in `useAgencyStore`.

---

## 8. Reports — `src/shared/api/reportApi.ts` (`downloadAgencyReport` only) + `src/modules/agency/accounting/reports/api.ts` + `src/modules/agency/recruiting/requests/api.ts` (`getWorkersReportDocument`)
Report generation and blob downloads.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `downloadAgencyReport(url, filter)` | GET | (dynamic url) | `ReportQueryParams` (params) | Blob | Generic blob downloader |
| `getWorkersReportDocument(requestId)` | GET | `/api/agency/recruiting/requests/{requestId}/WorkersReport` | — | Blob | Excel export of the request's workers |
| `downloadAgencyReport` (TableRequests · Actions → Export Booked Workers, recruiting only) | GET | `/api/agency/recruiting/requests/WorkersFile` | `AgencyRequestFilter` (query) | Blob | Workers booked in every request matching the grid filter, same columns as the Workers export |
| `getJobPositionsHoursWorked(filter)` | GET | `/api/agency/accounting/reports/{companyProfileId}/job-positions` | `AgencyReportFilter & { companyProfileId }` (params) | `AgencyCompanyJobPosition[]` | Hours per position |
| `getHoursWorkedReport(filter)` | GET | `/api/agency/accounting/reports/hours-worked` | `AgencyReportFilter` (params) | `HoursWorkedResume` | |
| `getTimesheetsReport(filter)` | GET | `/api/agency/accounting/reports/timesheets/file` | `AgencyReportFilter` (params) | Blob | USA agencies |
| `getT4Report(filter)` | GET | `/api/agency/accounting/reports/t4` | `AgencyReportFilter` (params) | Blob | Tax form export |
| `getCraPayrollReport(filter)` | GET | `/api/agency/accounting/reports/cra-payroll` | `AgencyReportFilter` (params) | Blob | CRA export |
| `getPaymentReport(filter)` | GET | `/api/agency/accounting/reports/payments` | `AgencyReportFilter` (params) | `PaginatedList<WeeklyPayrollItem>` | Weekly payroll summary |
| `downloadWeeklyPayrollReport(weekEnding)` | GET | `/api/agency/accounting/reports/payments/file` | `weekEnding` (param) | Blob | Excel |

**Types:** `ReportQueryParams`, `AgencyReportFilter`, `AgencyCompanyJobPosition`, `HoursWorkedResume`, `WeeklyPayrollItem` (the feature's `types.ts`)

> Backend-only: `/api/agency/accounting/reports/hours-worked/file` exists in the backend but has no frontend wrapper.

---

## 9. Requests — `src/modules/agency/recruiting/requests/api.ts`
Core job request lifecycle. Bases: `requestsUrl = /api/agency/recruiting/requests`, lists via `recruitingRequestsUrl = /api/agency/recruiting/requests`.

### Request CRUD
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `postAgencyRequest(model)` | POST | `/api/agency/recruiting/requests` | `CreateAgencyRequestModel` | `AgencyRequestDetail` | |
| `getAgencyRequestLookup(companyProfileId, requestId?)` | GET | `/api/agency/recruiting/requests/lookup` | `companyProfileId`, `requestId?` (params) | `AgencyRequestLookup` | Everything the request form needs in one call: job positions, locations, personnel, company users and — when `requestId` is sent — the request detail. Feeds create, edit and duplicate. With `requestId` the company profile is taken from the request itself |
| `duplicateAgencyRequest(sourceRequestId, model)` | POST | `/api/agency/recruiting/requests/{sourceRequestId}/Duplicate` | `CreateAgencyRequestModel` | `AgencyRequestDetail` | Creates a new request from the edited form; the backend copies the shift (unless the payload carries one), skills, requested-by / report-to contacts and job boards from the source request |
| `getAgencyRequests(filter)` | GET | `/api/agency/recruiting/requests` | `AgencyRequestFilter` (params) | `AgencyRequestsPagedResponse` | Recruiting-scoped list |
| `getAllAgencyRequests(filter)` | GET | `/api/agency/recruiting/requests/all` | `AgencyRequestFilter` (params) | `AgencyRequestListItem[]` | Unpaged |
| `getAgencyRequest(id)` | GET | `/api/agency/recruiting/requests/{id}` | — | `AgencyRequestDetail` | Carries `applicantsCount`, `runnersCount` and `workersCount` (all `WorkerRequests`, booked and rejected) for the tab counters, plus `skills`, `requestedBy` and `reportTo` so the detail page loads them in the same call |
| `updateAgencyRequest(id, model)` | PUT | `/api/agency/recruiting/requests/{id}` | `CreateAgencyRequestModel` | `AgencyRequestDetail` | |
| `approveAgencyRequest(id, model)` | PUT | `/api/agency/recruiting/requests/{id}/Approve` | `CreateAgencyRequestModel` | `void` | Review mode of `CreateRequest.vue` ("Save & Approve"); `PendingReview` → `Open` |
| `cancelAgencyRequest(id, payload)` | PUT | `/api/agency/recruiting/requests/{id}/Cancel` | `CancelRequestPayload` | `void` | Cancel + reason |
| `bulkCancelRequests(payload)` | PUT | `/api/agency/recruiting/requests/bulk-cancel` | `BulkCancelRequestsPayload` | `BulkCancelRequestsResult` | Cancel many at once |
| `bulkUpdateRecruiters(payload)` | PUT | `/api/agency/recruiting/requests/bulk-recruiters` | `BulkUpdateRecruitersPayload` | `void` | Replace recruiters on many at once; empty list unassigns. Admin/SuperAdmin only |
| `agencyRequestOpen(id)` | PUT | `/api/agency/recruiting/requests/{id}/Open` | id (in body) | `void` | Reopen |
| `agencyRequestSendInvitation(id)` | POST | `/api/agency/recruiting/requests/{id}/SendInvitation` | — | `void` | 120s timeout |
| `updateAgencyRequestIsAsap(id)` | PUT | `/api/agency/recruiting/requests/{id}/IsAsap` | — | `void` | Toggle ASAP |
| `updateAgencyPunchCardVisibilityStatusInApp(id)` | PUT | `/api/agency/recruiting/requests/{id}/PunchCardVisibilityStatusInApp` | — | `void` | |
| `getAgencyRequestShift(id)` | GET | `/api/agency/recruiting/requests/{id}/Shift` | — | `RequestShiftModel` | |
| `updateAgencyRequestShift(id, model)` | PUT | `/api/agency/recruiting/requests/{id}/Shift` | `RequestShiftModel` | `{ id; displayShift? }` | |
| `increaseWorkersQuantityByOne(id)` | PUT | `/api/agency/recruiting/requests/{id}/IncreaseWorkersQuantityByOne` | — | `void` | |
| `reduceWorkersQuantityByOne(id)` | PUT | `/api/agency/recruiting/requests/{id}/ReduceWorkersQuantityByOne` | — | `void` | |

### Request → Workers
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyRequestsWorkers(filter)` | GET | `/api/agency/recruiting/requests/{filter.requestId}/Workers` | `AgencyRequestWorkerFilter` (params) | `PaginatedList<AgencyRequestWorker>` | |
| `bookAgencyRequestWorker(requestId, workerId, model)` | POST | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/Book` | `BookWorkerModel` | `{ id: string }` | Assign worker |
| `updateAgencyRequestWorkerStartDate(requestId, id, model)` | PUT | `/api/agency/recruiting/requests/{requestId}/workers/{id}` | `BookWorkerModel` | `void` | |
| `rejectAgencyRequestWorker(requestId, workerId, model)` | PUT | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/Reject` | `RejectWorkerModel` | `void` | |

### Applicants
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `searchAgencyRequestApplicants(id, searchTerm)` | GET | `/api/agency/recruiting/requests/{id}/Applicants/Search` | `searchTerm` (param) | `ApplicantSearchResult[]` | |
| `getAgencyRequestApplicant(filter)` | GET | `/api/agency/recruiting/requests/{filter.requestId}/Applicants` | `AgencyRequestApplicantFilter` (params) | `PaginatedList<AgencyRequestApplicant>` | Every row carries its compliance counters (`complianceTotal`, `complianceCompleted`, `mandatoryPending`) |
| `getAgencyApplicants(filter)` | GET | `/api/agency/recruiting/applicants` | `AgencyApplicantsFilter` (params) | `AgencyApplicantsPagedResponse` | Applicants of every request of the agency. The page is a page of REQUESTS (`pageSize` counts requests) and each one carries all its matching applicants, so a request is never split; `totalApplicants` counts the whole filter |
| `postAgencyRequestApplicant(id, model)` | POST | `/api/agency/recruiting/requests/{id}/Applicants` | `CreateRequestApplicantModel` | `AgencyRequestApplicant` | |
| `deleteAgencyRequestApplicant(id, applicantId)` | DELETE | `/api/agency/recruiting/requests/{id}/Applicants/{applicantId}` | — | `void` | |
| `updateAgencyRequestApplicant(id, applicantId, model)` | PUT | `/api/agency/recruiting/requests/{id}/Applicants/{applicantId}` | `UpdateApplicantCommentsPayload` | `void` | |
| `changeApplicantStatus(id, applicantId, model)` | PUT | `/api/agency/recruiting/requests/{id}/Applicants/{applicantId}/Status` | `ChangeRequestApplicantStatusModel` | `void` | Fails when the transition is not valid for that applicant |
| `changeAgencyApplicantsStatus(model)` | PUT | `/api/agency/recruiting/applicants/Status` | `ChangeApplicantsStatusModel` | `ChangeApplicantsStatusResult` | Bulk change across requests: applies what it can and returns `skipped[]` with the reason for each one it left untouched |

### Request Contact People (RequestedBy / ReportTo)
The lists come inside `getAgencyRequest`; these endpoints only add and remove.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `postAgencyRequestRequestedBy(id, personId)` | POST | `/api/agency/recruiting/requests/{id}/RequestedBy/{personId}` | — | `void` | Who requested (company side) |
| `deleteAgencyRequestRequestedBy(id, personId)` | DELETE | `/api/agency/recruiting/requests/{id}/RequestedBy/{personId}` | — | `void` | |
| `postAgencyRequestReportTo(id, personId)` | POST | `/api/agency/recruiting/requests/{id}/ReportTo/{personId}` | — | `void` | Worker's supervisor |
| `deleteAgencyRequestReportTo(id, personId)` | DELETE | `/api/agency/recruiting/requests/{id}/ReportTo/{personId}` | — | `void` | |

> Recruiter assignment lives in the **Recruiting → Weekly Board** feature (per work day). See §20.

### Skills
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `postAgencyRequestSkill(id, model)` | POST | `/api/agency/recruiting/requests/{id}/Skills` | `AgencyRequestSkillModel` | `{ id: string }` | |
| `deleteAgencyRequestSkill(id, skillId)` | DELETE | `/api/agency/recruiting/requests/{id}/Skills/{skillId}` | — | `void` | |

### Sources (Job Boards)
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `setAgencyRequestSources(id, items)` | PUT | `/api/agency/recruiting/requests/{id}/sources` | `SetRequestJobBoardItem[]` | `void` | |

**Types:** `AgencyRequestFilter`, `AgencyRequestsPagedResponse`, `AgencyRequestListItem`, `AgencyRequestDetail`, `CreateAgencyRequestModel`, `RequestShiftModel`, `CancelRequestPayload`, `BulkCancelRequestsPayload`, `BulkCancelRequestsResult`, `AgencyRequestWorkerFilter`, `AgencyRequestWorker`, `BookWorkerModel`, `RejectWorkerModel`, `AgencyRequestApplicantFilter`, `AgencyRequestApplicant`, `AgencyApplicantsFilter`, `AgencyApplicant`, `AgencyRequestApplicants`, `AgencyApplicantsPagedResponse`, `ChangeApplicantsStatusModel`, `SkippedApplicant`, `ChangeApplicantsStatusResult`, `ApplicantSearchResult`, `CreateRequestApplicantModel`, `UpdateApplicantCommentsPayload`, `AgencyRequestSkillModel`, `AgencyRequestPersonItem`, `RequestJobBoard`, `SetRequestJobBoardItem` (the feature's `types.ts`)

**Pinia:** `agencyRequestFilter` in `useAgencyStore`.

---

## 10. Runners — `src/modules/agency/recruiting/requests/runners/api.ts`
Runners — recruiting pipeline of prospects per request (list, status transitions, interviews). Base: `/api/agency/recruiting/requests/{requestId}/runners`.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyRunners(requestId, filter)` | GET | `/api/agency/recruiting/requests/{requestId}/runners` | `AgencyRunnerFilter` (params) | `PaginatedList<RunnerListItem>` | |
| `searchAgencyRunnerProspects(requestId, searchTerm)` | GET | `/api/agency/recruiting/requests/{requestId}/runners/Search` | `searchTerm` (param) | `ApplicantSearchResult[]` | Search workers to add (workers only) |
| `getAgencyRunner(requestId, id)` | GET | `/api/agency/recruiting/requests/{requestId}/runners/{id}` | — | `RunnerDetail` | |
| `createAgencyRunner(requestId, model)` | POST | `/api/agency/recruiting/requests/{requestId}/runners` | `CreateRunnerModel` | `string` (id) | |
| `deleteAgencyRunner(requestId, id)` | DELETE | `/api/agency/recruiting/requests/{requestId}/runners/{id}` | — | `void` | Deletes the runner with its history and interviews; used by the Runners tab **and** the weekly board |
| `changeRunnerStatus(requestId, id, model)` | PUT | `/api/agency/recruiting/requests/{requestId}/runners/{id}/Status` | `ChangeRunnerStatusModel` | `void` | Pipeline transition |
| `createRunnerInterview(requestId, id, model)` | POST | `/api/agency/recruiting/requests/{requestId}/runners/{id}/Interview` | `CreateRunnerInterviewModel` | `string` (id) | Schedule interview |
| `rescheduleRunnerInterview(requestId, id, interviewId, model)` | PUT | `/api/agency/recruiting/requests/{requestId}/runners/{id}/Interview/{interviewId}/Reschedule` | `RescheduleRunnerInterviewModel` | `void` | |

**Types:** `AgencyRunnerFilter`, `RunnerListItem`, `RunnerDetail`, `CreateRunnerModel`, `ChangeRunnerStatusModel`, `CreateRunnerInterviewModel`, `RescheduleRunnerInterviewModel` (`src/modules/agency/recruiting/requests/runners/types`); `ApplicantSearchResult` (the feature's `types.ts`)

**UI:** `recruiting/requests/components/Runners.vue` (the request tab) and `recruiting/runners/pages/Runners.vue` (the cross-request board) both render `recruiting/runners/components/RunnersGrid.vue`, whose detail row is `RunnerDetailPanel` (history timeline + interviews); `requests/runners/*` keeps CreateRunner, RunnerActionsDropdown, RunnerActionModals (status, interview, history = the same panel in a modal, used by the weekly board) and `useRunnerActions`. See WORKFLOWS.md → Runner Pipeline Flow.

### Runners board → `src/modules/agency/recruiting/runners/api.ts`
Runners of every request of the agency, grouped by request. Base: `/api/agency/recruiting/runners`.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyRunners(filter)` | GET | `/api/agency/recruiting/runners` | `AgencyRunnersFilter` (params) | `AgencyRunnersPagedResponse` | Same contract as the applicants board: the page is a page of REQUESTS (`pageSize` counts requests), each one carries all its matching runners, only requests with runners appear; `totalRunners` counts the whole filter. `onlyMine` resolves to the requests the caller is recruiter of |
| `changeAgencyRunnersStatus(model)` | PUT | `/api/agency/recruiting/runners/Status` | `ChangeRunnersStatusModel` | `ChangeRunnersStatusResult` | Bulk change across requests: applies what it can and returns `skipped[]` with the reason (hired runner, request without runners, not found). `InterviewRescheduled` is never a target; `Hired` requires `startDate` |
| (Export) | GET | `/api/agency/recruiting/runners/File` | `AgencyRunnersFilter` (params) | Excel | Every runner of the filter, one row each |

**Types:** `RunnerRow`, `AgencyRunnersFilter`, `AgencyRunnerSortBy`, `AgencyRunner`, `AgencyRequestRunners`, `AgencyRunnersPagedResponse`, `ChangeRunnersStatusModel`, `SkippedRunner`, `ChangeRunnersStatusResult` (`src/modules/agency/recruiting/runners/types`)

**Pinia:** `agencyRunnersFilter` in `useAgencyStore`.

---

## 11. Timesheets (agency) — `src/modules/agency/recruiting/requests/timeSheetApi.ts`
Timesheets per request/worker. Base: `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/TimeSheets`.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyWorkerTimeSheetByDate(requestId, workerId, date)` | GET | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/TimeSheets` | `{ startDate, endDate }` (params) | `TimeSheetListItem[]` | Date range |
| `postAgencyWorkerTimeSheet(requestId, workerId, model)` | POST | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/TimeSheets` | `TimeSheetModel` | `{ id: string }` | |
| `updateAgencyWorkerTimeSheet(requestId, workerId, id, model)` | PUT | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/TimeSheets/{id}` | `TimeSheetModel` | `void` | |
| `deleteAgencyWorkerTimeSheet(requestId, workerId, id)` | DELETE | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/TimeSheets/{id}` | — | `void` | |
| `getAgencyTimeSheetUsages(requestId, workerId, id)` | GET | `/api/agency/recruiting/requests/{requestId}/workers/{workerId}/TimeSheets/{id}/Usages` | — | `TimeSheetUsagesModel` | Which invoices/pay stubs use it |

**Types:** `TimeSheetListItem`, `TimeSheetModel`, `TimeSheetUsagesModel` (`src/shared/company-profile/types`, `src/shared/punch-card/types` and the feature's `types.ts`)

---

## 12. Workers (agency view) — `src/modules/agency/recruiting/workers/api.ts`
Worker profile management from the agency's perspective.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getAgencyWorkers(filter)` | GET | `/api/agency/recruiting/workers` | `AgencyWorkerFilter` (params) | `PaginatedList<AgencyWorkerListItem>` | |
| `getAgencyWorkersDropdown(filter)` | GET | `/api/agency/recruiting/workers/Dropdown` | `{ searchTerm }` (params) | `AgencyWorkerDropdownItem[]` | Autocomplete |
| `getAgencyWorker(id)` | GET | `/api/agency/recruiting/workers/{id}` | — | `WorkerProfile` | |
| `updateApprovedToWork(id)` | PUT | `/api/agency/recruiting/workers/{id}/ApprovedToWork` | — | `void` | Toggle |
| `updateAgencyWorkerProfileDNU(id)` | PUT | `/api/agency/recruiting/workers/{id}/Dnu` | — | `void` | Toggle Do-Not-Use |
| `updateAgencyWorkerContractor(id)` | PUT | `/api/agency/recruiting/workers/{id}/IsContractor` | — | `void` | Toggle |
| `updateAgencyWorkerSubContractor(id)` | PUT | `/api/agency/recruiting/workers/{id}/IsSubcontractor` | — | `void` | Toggle |
| `updateWorkerProfileTaxCategory(payload)` | PUT | `/api/agency/recruiting/workers/{id}/tax-category` | `UpdateWorkerProfileFieldsPayload` | `void` | |
| `updateWorkerProfileTaxRate(payload)` | PUT | `/api/agency/recruiting/workers/{id}/tax-rate` | `UpdateWorkerProfileFieldsPayload` | `void` | |
| `updateWorkerProfileExternalId(payload)` | PUT | `/api/agency/recruiting/workers/{id}/ExternalId` | `UpdateWorkerProfileFieldsPayload` | `void` | |
| `updateWorkerProfileWcCode(payload)` | PUT | `/api/agency/recruiting/workers/{id}/WcCode` | `UpdateWorkerProfileFieldsPayload` | `void` | |
| `updateAgencyWorkerEmail(id, model)` | PUT | `/api/agency/recruiting/workers/{id}/Email` | `UpdateWorkerEmailModel` | `void` | |
| `agencyCommentWorker(id, comment)` | POST | `/api/agency/recruiting/workers/{id}/Comments` | `AgencyWorkerCommentModel` | `void` | |
| `getAgencyWorkerProfileRequestHistory(filter)` | GET | `/api/agency/recruiting/workers/{profileId}/RequestHistory` | `WorkerRequestHistoryFilter` (params: numberId, companyFullName, jobTitle, location, statuses, workerRequestStatuses, startWorkingFrom/To, sortBy, isDescending, paging) | `PaginatedList<WorkerRequestHistoryItem>` | Worker → Requests tab grid; Start/Finish = this worker's timesheets |
| `getAgencyWorkerProfileHolidays(id)` | GET | `/api/agency/recruiting/workers/{id}/Holidays` | — | `AgencyWorkerHoliday[]` | |
| `addUpdateAgencyWorkerProfileHolidays(id, data)` | POST | `/api/agency/recruiting/workers/{id}/Holidays` | `AgencyWorkerHoliday` | `void` | |
| `addNewHoliday(id, payload)` | POST | `/api/agency/recruiting/workers/{id}/Holidays/new-holiday` | `AddNewHolidayPayload` | `void` | Bulk holiday add |

**Types:** `AgencyWorkerFilter`, `AgencyWorkerListItem`, `AgencyWorkerDropdownItem`, `AgencyWorkerCommentModel`, `UpdateWorkerEmailModel`, `UpdateWorkerProfileFieldsPayload`, `AgencyWorkerHoliday`, `AddNewHolidayPayload`, `WorkerRequestHistoryFilter`, `WorkerRequestHistoryItem` (the feature's `types.ts`); `WorkerProfile` (`src/shared/worker-profile/types` and the feature's `types.ts`)

**Pinia:** `agencyWorkerProfileFilter` in `useAgencyStore`.

**Business Logic:** contractor/subcontractor flags affect payroll treatment; tax category/rate drive withholdings; holidays feed holiday pay.

---

## 13. Catalogs — `src/shared/api/catalogApi.ts`
Reference data (lookup tables).

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getGenders()` | GET | `/api/catalog/gender` | — | `Gender[]` | |
| `getIdentificationTypes()` | GET | `/api/catalog/identificationType` | — | `IdentificationType[]` | |
| `getAvailability()` | GET | `/api/catalog/availability` | — | `Availability[]` | Full-time, Part-time, ... |
| `getAvailabilityTimes()` | GET | `/api/catalog/availabilityTime` | — | `AvailabilityTime[]` | Morning, Evening, ... |
| `getDays()` | GET | `/api/catalog/day` | — | `Day[]` | |
| `fetchLifts()` | GET | `/api/catalog/lift` | — | `Lift[]` | |
| `fetchLanguages()` | GET | `/api/catalog/language` | — | `Language[]` | |
| `getWsibGroups()` | GET | `/api/catalog/wsibgroup` | — | `WsibGroup[]` | WSIB classifications (Canada) |
| `getSkills()` | GET | `/api/catalog/skills` | — | `Skill[]` | |
| `getIndustries()` | GET | `/api/catalog/industry` | — | `Industry[]` | |
| `getReasonCancellationRequest()` | GET | `/api/catalog/reasonCancellationRequest` | — | `CancellationReason[]` | |
| `getCompanyStatus()` | GET | `/api/catalog/companyStatus` | — | `CatalogItem<number>[]` | |
| `getSources()` | GET | `/api/catalog/source` | — | `Source[]` | Candidate/worker sources |
| `getSourcesForRequests()` | GET | `/api/catalog/source/requests` | — | `Source[]` | Job boards for requests |
| `getTaxCategories()` | GET | `/api/catalog/tax-categories` | — | `TaxCategory[]` | |
| `addIndustry(industry)` | POST | `/api/catalog/industry` | `{ id?, value }` | `Industry` | Add custom industry |

**Types:** from `src/shared/types/common`.

---

## 14. Company portal — `src/modules/company/profile/api.ts` + `src/modules/company/requests/api.ts` + `src/modules/company/invoices/api.ts`
Company portal (client) view of their profile, requests and workers.

### Profile & Locations
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCompanyProfile()` | GET | `/api/company/profile` | — | `CompanyProfileDetail` | Current company |
| `updateProfile(id, company)` | PUT | `/api/company/profile/{id}` | `CompanyProfileDetail` | `void` | |
| `getProfileLocations()` | GET | `/api/company/profile/locations` | — | `CompanyProfileLocationDetail[]` | |
| `createProfileLocation(model)` | POST | `/api/company/profile/locations` | `CompanyProfileLocationDetail` | `void` | |
| `updateProfileLocation(id, model)` | PUT | `/api/company/profile/locations/{id}` | `CompanyProfileLocationDetail` | `void` | |
| `deleteProfileLocation(id)` | DELETE | `/api/company/profile/locations/{id}` | — | `void` | |

### Job Positions
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCompanyJobPositions()` | GET | `/api/company/profile/jobpositions` | — | `CompanyJobPosition[]` | Roles without rates |
| `createCompanyJobPosition(model)` | POST | `/api/company/profile/jobpositions` | `CreateJobPositionModel` | `{ id }` | Company creates a role without rates (agency admin sets them) |

### Requests
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getRequests(filter)` | GET | `/api/company/requests` | `CompanyRequestFilter` (params) | `PaginatedList<CompanyRequestListItem>` | |
| `getRequest(id)` | GET | `/api/company/requests/{id}` | — | `CompanyRequestListItem` | |
| `createRequest(request)` | POST | `/api/company/requests` | `CreateAgencyRequestModel` | `{ id: string }` | |
| `editRequest(id, model)` | PUT | `/api/company/requests/{id}` | `{ requirements }` | `void` | |
| `getRequestShift(id)` | GET | `/api/company/requests/{id}/Shift` | — | `RequestShiftModel` | |
| `cancelRequest(id, reasonId, otherReason)` | PUT | `/api/company/requests/{id}/Cancel` | `{ cancellationReasonId, otherCancellationReason }` | `void` | |

### Request Workers
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getRequestWorkers(filter)` | GET | `/api/company/requests/{filter.requestId}/Workers` | `CompanyRequestWorkerFilter` (params) | `PaginatedList<CompanyRequestWorker>` | |
| `rejectCompanyRequestWorker(requestId, workerId, model)` | PUT | `/api/company/requests/{requestId}/workers/{workerId}/Reject` | `CommentsModel` | `void` | |
| `requestAnotherWorker(requestId, comment)` | POST | `/api/company/requests/{requestId}/workers/RequestNewWorker` | `CommentsModel` | `void` | Ask for replacement |

### TimeSheet
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCompanyWorkerTimeSheetByDate(requestId, workerId, date)` | GET | `/api/company/requests/{requestId}/workers/{workerId}/TimeSheets` | `{ startDate, endDate }` (params) | `CompanyTimeSheetListItem[]` | No rates |
| `postCompanyWorkerTimeSheet(requestId, workerId, model)` | POST | `/api/company/requests/{requestId}/workers/{workerId}/TimeSheets` | `CompanyTimeSheetModel` | `{ id: string }` | |
| `validateHoursTimeSheet(requestId, workerId, id, model)` | PUT | `/api/company/requests/{requestId}/workers/{workerId}/TimeSheets/{id}` | `CompanyTimeSheetModel` | `void` | |
| `updateCompanyRequestWorkerTimeSheet(requestId, workerId, id, model)` | PUT | `/api/company/requests/{requestId}/workers/{workerId}/TimeSheets/{id}` | `CompanyTimeSheetModel` | `void` | |
| `deleteCompanyWorkerTimeSheet(requestId, workerId, id)` | DELETE | `/api/company/requests/{requestId}/workers/{workerId}/TimeSheets/{id}` | — | `void` | |
| `companyTimeSheetClockIn(requestId, workerId, model)` | POST | `/api/company/requests/{requestId}/workers/{workerId}/TimeSheets/ClockIn` | `ClockInModel` | `ClockInResult` | GPS clock-in |

### Comments / Users / Contacts / Invoices
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCompanyUser()` | GET | `/api/company/profile/users` | — | `CompanyUserModel[]` | |
| `getCompanyUserDetail()` | GET | `/api/company/profile/users/detail` | — | `CompanyUserModel` | Current user |
| `createCompanyUser(model)` | POST | `/api/company/profile/users` | `CreateCompanyUserModel` | `void` | |
| `updateCompanyUser(id, user)` | PUT | `/api/company/profile/users/{id}` | `CompanyUserModel` | `void` | |
| `updateCompanyUserEmail(id, model)` | PUT | `/api/company/profile/users/{id}/Email` | `{ newEmail: string }` | `void` | Login email of another user of the company |
| `deleteCompanyUser(id)` | DELETE | `/api/company/profile/users/{id}` | — | `void` | |
| `getContactPeople()` | GET | `/api/company/profile/contactpeople` | — | `CompanyContactPersonModel[]` | |
| `saveContactPerson(model)` | POST | `/api/company/profile/contactpeople` | `CompanyContactPersonModel` | `void` | |
| `updateContactPerson(id, model)` | PUT | `/api/company/profile/contactpeople/{id}` | `CompanyContactPersonModel` | `void` | |
| `deleteContactPerson(id)` | DELETE | `/api/company/profile/contactpeople/{id}` | — | `void` | |
| `getCompanyInvoice(filter)` | GET | `/api/company/invoices` | `CompanyInvoiceFilter` (params) | `PaginatedList<CompanyInvoiceListItem>` | `pdfUrl` (1-hour SAS) once the PDF exists |
| `downloadCompanyInvoicePdf(invoiceId)` | GET | `/api/company/invoices/{invoiceId}/pdf` | — | `Blob` (`responseType: 'blob'`) | Same cached PDF as the agency download; only used when `pdfUrl` is `null` |
| `getCompanyRequestTimeSheetFile(requestId)` | GET | `/api/company/requests/{requestId}/TimeSheets/File` | — | Blob | Excel punch-card export, ownership-checked server-side |

**Types:** from `src/shared/company-profile/types`, `src/shared/punch-card/types`, `src/shared/types/invoice` (`InvoiceSummaryModel`) and each feature's `types.ts`. The sales deals/interactions enums + models live in `src/modules/agency/sales/clients/types.ts`; their API calls are in §4.

> **Enum mirror gotcha.** The API serializes enums as **ints** (System.Text.Json, no `JsonStringEnumConverter`), so `DealType`, `DealStatus`, `InteractionType`, `InteractionPurpose` and `InteractionStatus` in `src/modules/agency/sales/clients/types.ts` must match `Covenant.Common/Enums/` **numerically** — adding or reordering a member on one side without the other silently mislabels records. Label/color/icon maps (`DEAL_TYPE_LABELS`, `INTERACTION_TYPE_ICONS`, …) live next to the enums; `InteractionType.Mail` is labelled "Email" in the UI. Meaning of each value: `.docs/business/SALES_MODULE.md`.

**Pinia:** `companyRequestFilter` in `useCompanyStore`.

**Business Logic:** timesheet validation by the company feeds invoicing; clock-in captures GPS + time. Deals/interactions are owner-scoped end-to-end for sales users (admin/superadmin unscoped) — stricter than the list-only scoping of orders/clients (ROLES_PERMISSIONS.md). Concepts, catalogs and deal lifecycle: `.docs/business/SALES_MODULE.md`.

---

## 15. Locations — `src/shared/api/locationApi.ts`
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getCountries()` | GET | `/api/location/country` | — | `Country[]` | |
| `getProvinces(countryId)` | GET | `/api/location/province/{countryId}` | — | `Province[]` | |
| `getCities(provinceId)` | GET | `/api/location/city/{provinceId}` | — | `City[]` | |
| `createCity(city)` | POST | `/api/location/city` | `{ value, code?, province: { id } }` | `City` | Add custom city |
| `updateProvinceSettings(provinceId, settings)` | PUT | `/api/location/province/{provinceId}/settings` | `ProvinceSettings` | `void` | Global provincial rules; Policy `Admin` |
| `getLocationTax(locationId)` | GET | `/api/location/{locationId}/tax` | — | `LocationTax \| null` | Tax % per location (admin) |
| `upsertLocationTax(locationId, model)` | PUT | `/api/location/{locationId}/tax` | `LocationTax` | `void` | |

**Types:** `Country`, `Province`, `City`, `LocationTax` (`src/shared/types/common`)

Province settings (`ProvinceSettingsModal.vue`) persist through `updateProvinceSettings` directly — the modal calls the API on save and then emits to `Address.vue`, which only refreshes the local display model. They are **global per province** (admin-only), not part of the company-location save.

---

## 16. Agency notifications — `src/modules/agency/shared/notifications/api.ts`
In-app notification bell (agency roles). A single aggregated call returns every notification kind in one payload.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getNotifications()` | GET | `/api/agency/notifications` | — | `NotificationsResponse` | Grouped by type. Only kind: `pendingReviewRequests` (company requests waiting for approval; empty for sales-only users) |

**Types:** `NotificationsResponse`, `PendingReviewRequestNotification`, `AppNotification`, `NotificationGroup`, `NotificationType` (`src/modules/agency/shared/notifications/types`)

**Composable:** `useNotifications` loads once, maps each typed list to generic `AppNotification[]` grouped by `NotificationType`.

**UI:** `SidebarLogged.vue` owns the load; the user avatar at the sidebar footer shows a red dot when there are notifications and the user menu opens with a "Notifications" section (per-type count, or "Nothing to review").

**Extensibility:** a new kind = new list on backend `NotificationsModel` + new `NotificationType`/label/route + a mapper in `useNotifications`.

---

## 17. Sales-scoped lists — `src/modules/agency/sales/api.ts`
Sales-role-scoped lists (parallel to the recruiting-scoped lists in §9 and §4). Backend bases: `/api/agency/sales/requests`, `/api/agency/sales/clients` (`Controllers/Agencies/Sales/{RequestsController,ClientsController}.cs`).

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getSalesRequests(filter)` | GET | `/api/agency/sales/requests` | `AgencyRequestFilter` (params) | `AgencyRequestsPagedResponse` | |
| `getSalesCompanies(filter)` | GET | `/api/agency/sales/clients` | `AgencyCompanyFilter` (params) | `PaginatedList<AgencyCompanyListItem>` | Excel export of the same filter: `/api/agency/sales/clients/File` (used by `recruiting/clients/pages/Clients.vue` in the sales view) |

**Types:** `AgencyRequestFilter`, `AgencyRequestsPagedResponse`, `AgencyCompanyFilter`, `AgencyCompanyListItem` (the feature's `types.ts`)

**Usage:** `/sales/requests` and `/sales/companies` pages; shared detail pages resolve their base path via `useModuleBase`. The sales dashboard's interaction/deal client pickers use `getAgencyCompaniesList` (§4) instead — note that endpoint is **not** sales-scoped, so a sales user picks from every company of the agency.

---

## 18. Sales dashboard — `src/modules/agency/sales/dashboard/api.ts`
Live sales dashboard aggregates. Base: `/api/agency/sales/dashboard` (backend
`Covenant.Api/Covenant.Api/Controllers/Agencies/Sales/DashboardController.cs`). Owner-scoped exactly like deals and interactions: a
sales user always sees only their own rows, admin/superadmin see the whole agency and may pass `ownerId`.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getSalesDashboard(filter)` | GET | `/api/agency/sales/dashboard` | `DealsByStatusFilter` | `SalesDashboardModel` | Every card in one round trip: `summary`, `dealsByStatus` (driven by the filter), `recentClients`, `recentInteractions`, `recentDeals`. Page load and post-save refresh |
| `getDealsByStatus(filter)` | GET | `/api/agency/sales/dashboard/deals-by-status` | `DealsByStatusFilter` | `DealsByStatusModel` | Feeds the "Deals by status" column chart when only the range/status filter changes |
| `getSalesDashboardSummary()` | GET | `/api/agency/sales/dashboard/summary` | — | `SalesDashboardSummary` | Feeds the "This quarter" meters and the header period label |
| `getRecentClients()` | GET | `/api/agency/sales/dashboard/recent-clients` | — | `SalesRecentClient[]` | Feeds the "Clients" card: the 10 clients with the most recent interaction, newest first; no `ownerId` param |
| `getRecentInteractions()` | GET | `/api/agency/sales/dashboard/recent-interactions` | — | `CompanyInteraction[]` | Feeds the "Log Interactions" card: the 6 newest interactions across all clients; no `ownerId` param |
| `getRecentDeals()` | GET | `/api/agency/sales/dashboard/recent-deals` | — | `Deal[]` | Feeds the "Deals" card: the 6 deals with the latest `Date` across all clients; no `ownerId` param |

**Query params (`DealsByStatusFilter`):** `dateFrom` / `dateTo` (inclusive calendar dates `yyyy-MM-dd`,
both or none; the current UTC month when omitted; 400 when `dateTo` precedes `dateFrom`), `statuses`
(optional `DealStatus[]`, serialized `statuses[0]=0&statuses[1]=3` by the qs `indices` format), `ownerId`
(honored only for admin/superadmin).

**Types** (`src/modules/agency/sales/dashboard/types.ts`): `SalesPeriodRange`, `DealStatusSummary`,
`InteractionTypeSummary`, `DealsByStatusFilter`, `DealsByStatusModel`, `SalesDashboardSummary`, `SalesRecentClient`,
`SalesDashboardModel`, `SalesBarPoint`, `SalesMeter`. Enum fields travel as numeric values.

**UI:** `sales/dashboard/pages/Dashboard.vue` (layout in SIGOOK_WEB_STRUCTURE.md). KPI definitions:
`.docs/business/SALES_MODULE.md`.

### Response shape

```jsonc
// GET /api/agency/sales/dashboard?dateFrom=2026-09-06&dateTo=2026-09-12
{
  "summary": { /* same as /summary */ },
  "dealsByStatus": { /* same as /deals-by-status for the given range */ },
  "recentClients": [ /* same as /recent-clients */ ],
  "recentInteractions": [ /* same as /recent-interactions */ ],
  "recentDeals": [ /* same as /recent-deals */ ]
}

// GET /api/agency/sales/dashboard/deals-by-status?dateFrom=2026-09-06&dateTo=2026-09-12
{
  "period": { "from": "2026-09-06T00:00:00", "to": "2026-09-12T00:00:00",
              "label": "Sep 6 - Sep 12, 2026" },
  "totalCount": 9,
  "totalValue": 41500.00,
  "items": [ { "status": 0, "count": 3, "totalValue": 12000.00 } ]  // one row per status, zero-filled
}

// GET /api/agency/sales/dashboard/summary
{
  "asOf": "2026-09-09T15:00:00Z",
  "quarter": { "from": "2026-07-01T00:00:00", "to": "2026-09-30T00:00:00", "label": "Q3 2026" },
  "week":    { "from": "2026-09-06T00:00:00", "to": "2026-09-12T00:00:00", "label": "Sep 6 - Sep 12, 2026" },
  "pipeline": [ { "status": 0, "count": 24, "totalValue": 180000.00 } ],  // 7 rows, enum order
  "activity": [ { "type": 0, "count": 42 } ]                              // 4 rows, enum order
}

// GET /api/agency/sales/dashboard/recent-clients
[
  { "id": "…", "fullName": "Acme", "email": "ops@acme.com", "lastInteractionAt": "2026-09-10T12:00:00" }
]  // up to 10, newest interaction first; clients without interactions never appear
```

`from`/`to` are **UTC calendar dates**, serialized without an offset so the browser renders them
verbatim; `to` is inclusive. The summary windows are resolved server-side by
`SalesService.GetPeriodWindow` (UTC, week Sunday–Saturday); the deals-by-status window comes from the
requested `dateFrom`/`dateTo` (or the current UTC month) through `SalesService.GetDateWindow`.

### Refresh behavior

```
Dashboard.vue onMounted (full-page b-loading until both settle)
├─ getSalesDashboard({dateFrom, dateTo}) → GET .../dashboard                 [LIVE]  one call, all five cards
└─ useCurrentAgent.loadAgentName()       → GET /api/agency/profile/personnel [LIVE]

date range change / status filter change → getDealsByStatus() only
{Interaction,Deal,Client,ClientInteractions}Modal @saved → onSaved → getSalesDashboard() again
  (no full-page overlay; a list that is empty shows an inline spinner instead of its empty text)
```

The whole dashboard is live; nothing is cached and there is no static JSON left. Each dashboard
request runs the agency/personnel action filters once, so one aggregate call replaces five rounds of
them. `loadDealsByStatus` and `loadDashboard` share a request counter so a fast range or status change
cannot render a stale deals-by-status block. The five per-card endpoints remain for direct use.

**Known limits:**
- An unbindable `period` (e.g. `?period=99`) falls back to the default week rather than returning 400 —
  the API sets `SuppressModelStateInvalidFilter`, so this matches every other filter. A value that
  *does* bind but is outside the enum is rejected by `GetDealsByStatusFilterValidator` with a 400.
- No quarterly goal exists in the schema, so the dashboard has no goal donut.
- The client form is create-only from the modal (no edit/delete path).

---

## 19. Email preferences — `src/shared/api/sharedApi.ts`
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `unsubscribe(model)` | POST | `/api/emailpreferences/Unsubscribe` | `UnsubscribeRequest` (`email` + optional `typeId`) | `void` | No auth required; the backend resolves whether the email belongs to a user or a candidate, and defaults `typeId` to `NewRequestNotifyWorker` (10) when omitted |

---

## 20. Weekly board — `src/modules/agency/recruiting/weekly-board/api.ts`

Board where the agency assigns orders to recruiters per work day, and each recruiter records the runners they sent. It is the only place recruiters are assigned. Admin board (`getWeeklyBoard`) shows all recruiters with counts; recruiter board (`getRecruiterWeeklyBoard`) is scoped to the recruiter from the token and includes the runners sent. Base: `/api/agency/recruiting/weeklyboard`.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getWeeklyBoard(filter)` | GET | `/api/agency/recruiting/weeklyboard` | `WeeklyBoardFilter` (params) | `WeeklyBoard` | Admin board grouped by recruiter |
| `getRecruiterWeeklyBoard(filter)` | GET | `/api/agency/recruiting/weeklyboard/mine` | `WeeklyBoardFilter` (params) | `RecruiterWeeklyBoard` | Current recruiter's board + sent workers |
| `getRequestRunners(requestId)` | GET | `/api/agency/recruiting/weeklyboard/{requestId}/runners` | — | `WeeklyBoardRunner[]` | All runners sent to an order across every recruiter/day (whole history) |
| `assignRecruiters(payload)` | POST | `/api/agency/recruiting/weeklyboard` | `AssignRecruitersPayload` | `void` | Assign recruiter(s) to an order per day |
| `unassignRecruiter(payload)` | DELETE | `/api/agency/recruiting/weeklyboard` | `UnassignRecruiterPayload` (params) | `void` | Remove a day assignment |
| `moveAssignment(payload)` | POST | `/api/agency/recruiting/weeklyboard/move` | `MoveAssignmentPayload` | `void` | Move assignment to another recruiter/day (keeps its runners; drag & drop) |
| `addRunner(payload)` | POST | `/api/agency/recruiting/weeklyboard/runner` | `AddRunnerPayload` | `void` | Recruiter sends a runner (delegates to `IRunnerService.CreateRunner`); adds a request note `"{workerName} was sent"` |

**Types:** `WeeklyBoard`, `RecruiterWeeklyBoard`, `WeeklyBoardRecruiterRow`, `WeeklyBoardAssignment`, `WeeklyBoardDispatch`, `WeeklyBoardFilter`, `AssignRecruitersPayload`, `UnassignRecruiterPayload`, `MoveAssignmentPayload`, `DispatchWorkersPayload`, `RemoveWorkerPayload` (`src/modules/agency/recruiting/weekly-board/types`)

**UI:** `recruiting/weekly-board/` — `WeeklyBoard.vue` page switching between `AdminWeeklyBoard.vue` and `RecruiterWeeklyBoard.vue`, plus `AssignRecruiterModal.vue`.

---

## 21. User notifications — `src/shared/api/userNotificationApi.ts`
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getUserNotifications()` | GET | `/api/usernotification` | — | `UserNotificationItem[]` | In-app inbox |
| `updateUserNotification(model)` | PUT | `/api/usernotification` | `UserNotificationItem` | `void` | Mark read/update |

**Types:** `UserNotificationItem` (`src/shared/types/common`)

---

## 22. Landing site — `src/modules/landing/api.ts`
Public landing site endpoints (no auth).

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getJobs(filter)` | GET | `/api/website/jobs` | `JobSearchFilter` (params; `countries` defaults to `['USA','CA']`) | `JobViewModel[]` | Public job search |
| `submitContactForm(contact)` | POST | `/api/website/contact` | `ContactForm` | `void` | |
| `submitCandidate(formData)` | POST | `/api/website/candidate` | FormData (multipart) | `void` | Public candidate apply |
| `submitCandidateApplication(data, requestId?)` | POST | `/api/website/candidate` | `CandidateApplyPayload` (multipart: `data` + resume file) | `void` | New applicant; builds the multipart from the form |
| `startChat(captchaResponse)` | POST | `/api/chat` | `StartChatModel` (`site: 2`) | `string` (conversation id) | Website assistant; reCAPTCHA token required |
| `sendChatMessage(conversationId, message, onEvent)` | POST | `/api/chat/{conversationId}/messages` | `SendChatMessageModel` | `void` (server-sent events → `ChatStreamEvent` per `onEvent`) | Uses `fetch`, not `api`, because the reply streams; throws `ChatRequestError` with the status |
| `uploadChatResume(conversationId, file)` | POST | `/api/chat/{conversationId}/resume` | FormData (multipart, `file`) | `ChatResumeModel` | PDF/DOC/DOCX |
| `submitRegisteredApplication(email, requestId)` | POST | `/api/website/candidate` | `RegisteredApplyPayload` (multipart: `data` only) | `void` | "Already Registered" tab: email + request only; the consumer resolves the existing worker/candidate and creates the applicant |

**Types:** `JobSearchFilter`, `JobViewModel`, `ContactForm`, `CandidateFormData`, `CandidateApplyPayload`, `RegisteredApplyPayload`, `StartChatModel`, `ChatConversationModel`, `SendChatMessageModel`, `ChatResumeModel`, `ChatStreamEvent`, `ChatMessage` (`src/modules/landing/types`)

---

## 23. Worker portal — `src/modules/worker/{requests,profile,register,activity}/api.ts` + `src/shared/worker-profile/api.ts` (profile sections) + `src/modules/agency/recruiting/workers/api.ts` (wage/timesheet history)
Worker portal: profile build, applications, timesheet.

### Requests (Job Applications)
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getJobs(filter)` | GET | `/api/worker/requests` | `WorkerRequestFilter` (params) | `PaginatedList<WorkerRequestListItem>` | Available jobs. API filter is `GetWorkerRequestsFilter` (`sortBy`: NumberId/Rate + `isDescending`, newest first by default; `numberId` exact, `jobTitle` contains); desktop sorts by the `numberId`/`workerRate` column headers and searches through the searchable `numberId`/`jobTitle` columns, touch widths through `MobileFiltersPanel` (both fields + the `WorkerRequestSortOptions` presets). No status filter: a booked worker only sees booked rows and an unbooked one only available rows |
| `getWorkerRequest(id)` | GET | `/api/worker/requests/{id}` | — | `WorkerRequestDetail` | Includes `responsibilities`, `displayShift` and `skills` (names) |
| `workerRequestApplySelf(requestId, model)` | POST | `/api/worker/requests/{requestId}/Apply/` | `WorkerRequestApplyModel` | `void` | Self-apply; the worker comes from the token, `email` in the body is ignored |
| `requestApplyByEmail(numberId, email)` | POST | `/api/worker/requests/Apply` | `WorkerRequestApplyModel` | `void` | Anonymous invitation apply (`/worker-apply?n=&e=`): resolves the email to a worker of the request's agency first, then to a candidate of that agency (not DNU) |

### TimeSheet
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `workerRegisterTime(requestId, lat, lon)` | POST | `/api/worker/requests/{requestId}/timesheet` | `{ latitude, longitude }` | `void` | Clock-in with GPS |
| `getPunchStatus(requestId, latitude, longitude)` | GET | `/api/worker/requests/{requestId}/timesheet/punch-status/{latitude}/{longitude}` | — | `PunchStatus` (`clockType`, `clockIn`, `clockOut`, `dayHours`, `weekHours`) | One call for the whole punch card: next punch (ClockOut while the latest punch is open and under 14 h, ClockIn otherwise), the stamps of the open or today's punch, and the hours since Sunday. Coordinates resolve the time zone. Replaces `clock-type`, which the API keeps only (`[Obsolete]`) for older mobile builds |

### Comments
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getMyComments(filter)` | GET | `/api/worker/comments` | `WorkerCommentFilter` (params) | `WorkerCommentList` | Feedback written about the signed-in worker |

### Profile
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getMyProfile()` | GET | `/api/worker/profile/me` | — | `WorkerProfileDetail` | |
| `registerWorker(payload, requestId?)` | POST | `/api/worker/profile?requestId=` | FormData (multipart) | `string` (profile id) | Registration; `requestId` (request number from `/register-worker/:requestId`) also adds the new worker as applicant |

### Activity — `src/modules/worker/activity/api.ts`
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `getActivitySummary(weekStart)` | GET | `/api/worker/activity/summary?weekStart=` | `weekStart` = local Sunday `YYYY-MM-DD` | `WorkerActivitySummary` (`lastPayStub`, `weekHours`) | Summary cards; "Last pay" hidden for USA workers |
| `getWorkerWeekTimeSheets(weekStart)` | GET | `/api/worker/activity/timesheets?weekStart=` | `weekStart` = local Sunday `YYYY-MM-DD` | `WorkerWeekTimeSheets` (`weekStart`, `weekEnd`, `hours` totals, `items`) | One row per day: clock in/out (rounded when present), break, regular/OT/holiday/total hours, `status` (Open/Pending/Approved/Paid) and the adjustments (missing hours, bonus, deductions, reimbursements + descriptions) shown in the detail sheet. Next week is disabled on the current week |
| `getWorkerHistory(filter)` | GET | `/api/worker/history` | `WorkerHistoryFilter` (pagination + `status`: Past/Completed/Ended; Activity sends `Past` by default, Jobs sends `Active`) | `PaginatedList<WorkerAssignmentListItem>` | One row per assignment (`WorkerRequest`) with client, start/end and hours worked. Rows are read-only |
| `getWorkerPayStubs(filter)` | GET | `/api/worker/paystubs` | `WorkerPayStubFilter` (pagination + `year`) | `PaginatedList<WorkerPayStubListItem>` | Newest week first; `pdfUrl` (1-hour SAS) once the PDF exists |
| `getWorkerPayStubYears()` | GET | `/api/worker/paystubs/years` | — | `number[]` | Years with pay stubs, newest first; empty → "no pay stubs yet" |
| `getWorkerPayStubYtd(year)` | GET | `/api/worker/paystubs/ytd/{year}` | — | `WorkerPayStubYtd` (`earnings`, `totalDeductions`, `totalPaid`) | |
| `downloadWorkerPayStubPdf(payStubId)` | GET | `/api/worker/paystubs/{payStubId}/pdf` | — | Blob | 404 when the pay stub belongs to another worker; only used when `pdfUrl` is `null` |

### Job Experience
| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `createWorkerWorkExperience(id, model)` | POST | `/api/worker/profile/{id}/JobExperience` | `WorkerJobExperienceModel` | `void` | |
| `editWorkerWorkExperience(id, expId, model)` | PUT | `/api/worker/profile/{id}/JobExperience/{expId}` | `WorkerJobExperienceModel` | `void` | |
| `deleteWorkerWorkExperience(id, expId)` | DELETE | `/api/worker/profile/{id}/JobExperience/{expId}` | — | `void` | |

### SIN / Documents (all FormData multipart)
| Function | HTTP Method | Endpoint | Notes |
|----------|------------|----------|-------|
| `createWorkerSin(id, formData)` | POST | `/api/worker/profile/{id}/SinInformation` | Canadian SIN |
| `createWorkerDocuments(id, formData)` | POST | `/api/worker/profile/{id}/Documents` | |
| `createWorkerResume(id, formData)` | POST | `/api/worker/profile/{id}/Resume` | |
| `createWorkerLicenses(id, formData)` | POST | `/api/worker/profile/{id}/Licenses` | |
| `deleteWorkerLicenses(id, licenseId)` | DELETE | `/api/worker/profile/{id}/Licenses/{licenseId}` | |
| `createWorkerCertificates(id, formData)` | POST | `/api/worker/profile/{id}/Certificates` | |
| `deleteWorkerCertificates(id, certId)` | DELETE | `/api/worker/profile/{id}/Certificates/{certId}` | |
| `createWorkerOtherDocuments(id, formData)` | POST | `/api/worker/profile/{id}/OtherDocument` | |
| `deleteWorkerOtherDocuments(id, docId)` | DELETE | `/api/worker/profile/{id}/OtherDocument/{docId}` | |
| `createWorkerImage(id, formData)` | POST | `/api/worker/profile/{id}/ProfileImage` | Profile picture |

### Profile Sections
| Function | HTTP Method | Endpoint | Request Type |
|----------|------------|----------|--------------|
| `createWorkerBasicInformation(id, model)` | POST | `/api/worker/profile/{id}/BasicInformation` | `WorkerBasicInformationModel` |
| `createWorkerContactInformation(id, model)` | POST | `/api/worker/profile/{id}/ContactInformation` | `WorkerContactInformationModel` |
| `createWorkerEmergencyInformation(id, model)` | POST | `/api/worker/profile/{id}/EmergencyInformation` | `WorkerEmergencyInformationModel` |
| `createWorkerOther(id, model)` | POST | `/api/worker/profile/{id}/OtherInformation` | `WorkerOtherInformationModel` |

### Preferences & Skills
| Function | HTTP Method | Endpoint | Request Type |
|----------|------------|----------|--------------|
| `createWorkerAvailabilities(id, model)` | POST | `/api/worker/profile/{id}/Availabilities` | `WorkerCatalogItem[]` |
| `createWorkerAvailabilityTimes(id, model)` | POST | `/api/worker/profile/{id}/AvailabilityTimes` | `WorkerCatalogItem[]` |
| `createWorkerAvailabilityDays(id, model)` | POST | `/api/worker/profile/{id}/AvailabilityDays` | `WorkerCatalogItem[]` |
| `createWorkerLocationPreferences(id, model)` | POST | `/api/worker/profile/{id}/LocationPreferences` | `WorkerCatalogItem[]` |
| `createWorkerLanguages(id, model)` | POST | `/api/worker/profile/{id}/Languages` | `WorkerCatalogItem[]` |
| `createWorkerSkills(id, model)` | POST | `/api/worker/profile/{id}/Skills` | `string[]` |

### Wage & TimeSheet History
| Function | HTTP Method | Endpoint | Request Type | Response Type |
|----------|------------|----------|--------------|---------------|
| `getWorkerProfileWageHistory(filter)` | GET | `/api/agency/recruiting/workers/{profileId}/WageHistory` | `WorkerPayStubHistoryFilter` (params: payStubNumber, weekEndingFrom/To, sortBy, isDescending, paging) | `PaginatedList<WorkerWageHistoryItem>` — each row carries `accumulated*` running totals (oldest → that row, all-time) |
| `getWorkerProfileTimeSheetHistory(filter)` | GET | `/api/agency/recruiting/workers/{profileId}/TimeSheetHistory` | `WorkerTimeSheetHistoryFilter` (params: companyName, numberId, dateFrom/To, sortBy, isDescending, paging) | `PaginatedList<WorkerTimeSheetHistoryItem>` — each row carries `accumulated*Hours` running totals (inclusive by date) |

**Types:** from `src/shared/worker-profile/types` and each feature's `types.ts`; `ClockType` enum from `src/shared/constants/enums`.

**Pinia:** `workerProfile` (partial) in `useWorkerStore`.

**Business Logic:** registration is multipart (file uploads); profile is split into sections for partial completion; wage/timesheet history gives earnings transparency.

---

## Index by entity

| Entity | Section | Notable Features |
|--------|---------|------------------|
| **Agency** | §2 | Multi-location, personnel, attendance, accessible agencies, assignable roles |
| **Candidate** | §3 | Convert to worker, skills, documents, bulk upload |
| **Company** (agency view) | §4 | Locations, job positions, contacts, documents, settings, users, deals, interactions |
| **Company** (self) | §14 | Requests, workers, timesheet validation, users, invoices |
| **Request** | §9 | Workers, applicants, skills, shift, sources, bulk cancel |
| **Runner** | §10 | Recruiting pipeline per request + cross-request board |
| **WeeklyBoard** | §20 | Recruiter day assignments + runners sent |
| **Sales** | §17, §18, §4 | Sales-scoped lists; live dashboard aggregates; deals + interactions CRUD (owner-scoped) |
| **Worker** (agency view) | §12 | Flags (DNU, contractor), tax, holidays, request history |
| **Worker** (self) | §23 | Profile build, applications, punch card, wage history |
| **Invoice** | §5 | Preview, PDF, email, status, linked pay stubs |
| **PayStub** | §7 | Generation, bulk email, subcontractor report, skip numbers |
| **TimeSheet** | §11 | Per request/worker, date range, usages |
| **Note** | §6 | Worker notes read+create only; others full CRUD |
| **Location** | §15 | Country > province > city, provincial settings, location tax |
| **Catalog** | §13 | Reference data incl. sources and tax categories |
| **Report** | §8 | T4, CRA, hours worked, payments, payroll Excel |
| **Account** | §1 | Email change, deactivation |
| **Website** | §22 | Public job search, contact form, candidate apply |
| **Notification** | §16, §21 | Agency bell (aggregated) / user inbox |
| **Email preferences** | §19 | Unsubscribe |
| **Auth** | §24 | Token, userinfo, password reset, email confirmation |

---

## 24. Auth — `src/app/security/authApi.ts`

The only API file that targets `VUE_APP_SECURITY_SERVER` (the Covenant.Api host, which embeds the OpenIddict server) instead of `VUE_APP_URL_API`. Uses its own bare axios instance (no auth interceptor, no 401 retry). Consumed by `security/securityService.ts` and `pages/auth/*`.

| Function | HTTP Method | Endpoint | Request Type | Response Type | Notes |
|----------|------------|----------|--------------|---------------|-------|
| `requestPasswordToken(email, password)` | POST | `/connect/token` | form-urlencoded `grant_type=password`, `client_id`, `scope`, `username`, `password` | `TokenResponse` | No `id_token`. 400 → `TokenErrorResponse` with `error_description` ∈ `invalid_credentials`, `inactive_user`, `email_not_confirmed`, `locked_out` |
| `fetchUserInfo(tokenType, accessToken)` | GET | `/connect/userinfo` | Bearer header | `UserInfoResponse` | `role` is string or string[] |
| `requestPasswordResetCode(email)` | POST | `/Password/forgot` | `{ email }` | `void` | 202 even when nothing is sent (60-s cooldown, 3 codes/hour and 6/day per user server-side); 429 past 10 requests per IP in 10 min |
| `resetPasswordWithCode(payload)` | POST | `/Password/reset` | `ResetPasswordWithCodePayload` | `void` | 400 → `PasswordResetErrorResponse` with `error` ∈ `invalid_code`, `code_expired`, `too_many_attempts`, `password_policy` (+ `messages`); 429 past 10 requests per IP in 10 min (shared with `/Password/forgot`) |
| `resendConfirmationLink(email)` | POST | `/Account/ResendConfirmationLink?userName=` | query param | `void` | Called from the `email_not_confirmed` login error; always 200 |
| `confirmEmail(payload)` | POST | `/Account/ConfirmEmail` | `ConfirmEmailPayload` | `void` | `/confirm-email` page; 400 → `PasswordResetErrorResponse` with `error = invalid_token`; already-confirmed users get 200 |
| `createPassword(payload)` | POST | `/Account/CreatePassword` | `CreatePasswordPayload` | `void` | `/create-password` page; also confirms the email. 400 → `error` ∈ `invalid_token`, `password_policy` (+ `messages`) |

**Types:** `TokenResponse`, `TokenErrorResponse`, `UserInfoResponse`, `ResetPasswordWithCodePayload`, `ConfirmEmailPayload`, `CreatePasswordPayload`, `PasswordResetErrorResponse` (`src/shared/types/security`)
