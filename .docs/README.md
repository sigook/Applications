# Covenant/Sigook Platform - Documentation Index

## Business

| Document | Description |
|----------|-------------|
| [BUSINESS_MODEL.md](./business/BUSINESS_MODEL.md) | Business model, actors, value proposition, and system flow |
| [BILLING_RULES.md](./business/BILLING_RULES.md) | Invoice generation, HST/GST, rates, markup calculations |
| [PAYROLL_RULES.md](./business/PAYROLL_RULES.md) | Pay stub generation flow, payroll calculations, deductions (CPP, EI), federal and provincial taxes |
| [TIMESHEET_RULES.md](./business/TIMESHEET_RULES.md) | Hours calculations (regular, overtime, night shift, holiday), validations |
| [WORKFLOWS.md](./business/WORKFLOWS.md) | Detailed step-by-step flows (Worker Registration, Job Matching, Payroll, etc.) |
| [REQUEST_STATE_MANAGEMENT.md](./business/REQUEST_STATE_MANAGEMENT.md) | Request lifecycle and state transitions |
| [ROLES_PERMISSIONS.md](./business/ROLES_PERMISSIONS.md) | The 7 roles, role groups, sales data scoping, user creation rules |
| [SALES_MODULE.md](./business/SALES_MODULE.md) | Sales module: clients, interactions, deals (catalogs + lifecycle), ownership rule, dashboard KPIs |
| [CHATBOT.md](./business/CHATBOT.md) | Website assistant: visitor flows, client recognition, limits, retention, models, switches |

## Technical

| Document | Description |
|----------|-------------|
| [ARCHITECTURE.md](./technical/ARCHITECTURE.md) | Tech stack, layers, modules, and project organization |
| `technical/openapi.json` | OpenAPI 3.0 specification — the source of truth for every endpoint. Generated on each API build and committed; regenerate after adding endpoints. Browse it with Scalar at `/scalar` on the API in Dev/Staging (raw document at `/openapi/v1.json`) |
| [ENTITIES_RELATIONSHIPS.md](./technical/ENTITIES_RELATIONSHIPS.md) | Main entities, relationships, and data model diagrams |
| [DEVELOPMENT_COMMANDS.md](./technical/DEVELOPMENT_COMMANDS.md) | Build, run, and test commands for each project |
| [PIPELINES.md](./technical/PIPELINES.md) | Azure DevOps CI/CD pipelines, triggers, templates, deployment URLs |
| [SIGOOK_MCP.md](./technical/SIGOOK_MCP.md) | Sigook.Mcp — MCP server for AI harnesses: tools, PKCE login with Microsoft 365, environments, embedded import instructions (prompt + resources) |
| [SIGOOK_WEB_API_MAP.md](./technical/SIGOOK_WEB_API_MAP.md) | Sigook.Web (Vue 3 agency portal) — every feature `api.ts` mapped to backend endpoints, types, and Pinia stores; live sales dashboard aggregates (§18) |
| [SIGOOK_WEB_STRUCTURE.md](./technical/SIGOOK_WEB_STRUCTURE.md) | Sigook.Web — folder layout, routes, views grouped by feature (incl. sales dashboard layout), Pinia stores, global plumbing |
| [SIGOOK_APP_STRUCTURE.md](./technical/SIGOOK_APP_STRUCTURE.md) | Sigook.App (Flutter worker app) — folder layout, feature anatomy, error-handling flow, core widget/service catalogue, environments, new-feature walkthrough |

---

## Quick Start

**Understand the business:**
1. [BUSINESS_MODEL.md](./business/BUSINESS_MODEL.md) — what problem the platform solves
2. [WORKFLOWS.md](./business/WORKFLOWS.md) — main flows

**Backend development:**
1. [ARCHITECTURE.md](./technical/ARCHITECTURE.md) — layers and modules
2. [ENTITIES_RELATIONSHIPS.md](./technical/ENTITIES_RELATIONSHIPS.md) — data model
3. `technical/openapi.json` — available endpoints (OpenAPI spec; build it, or open `/scalar` on the API)

**Modify payroll:**
1. [PAYROLL_RULES.md](./business/PAYROLL_RULES.md) — calculation rules
2. Code: `Covenant.Api/Covenant.Core.BL/Services/Accounting/` (PayStubService, DeductionImportService)

**Modify billing:**
1. [BILLING_RULES.md](./business/BILLING_RULES.md) — billing rules
2. Code: `Covenant.Api/Covenant.Core.BL/Services/Accounting/Invoices/` (InvoiceService, CanadaInvoiceStrategy, UsaInvoiceStrategy)

**Modify timesheets:**
1. [TIMESHEET_RULES.md](./business/TIMESHEET_RULES.md) — hours calculation rules
2. Code: `Covenant.Api/Covenant.Core.BL/Services/Requests/TimesheetService.cs`

**Modify the sales module / dashboard:**
1. [SALES_MODULE.md](./business/SALES_MODULE.md) — concepts, deal lifecycle, KPI definitions
2. [SIGOOK_WEB_STRUCTURE.md](./technical/SIGOOK_WEB_STRUCTURE.md) (routes, `Dashboard.vue` layout, `sales_dashboard/` components) + [SIGOOK_WEB_API_MAP.md](./technical/SIGOOK_WEB_API_MAP.md) §4 (deals/interactions CRUD + modal wiring) and §18 (dashboard aggregate endpoints)
3. Code: `Sigook.Web/src/modules/agency/sales/dashboard/`; backend `Covenant.Api/Covenant.Api/Controllers/Agencies/Sales/`

---

## Maintenance

Keep this documentation updated when you change business rules, add modules/services, modify the architecture, add endpoints, or change the data model.
