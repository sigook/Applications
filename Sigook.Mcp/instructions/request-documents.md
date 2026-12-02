---
name: request-documents
title: Upload documents to the workers of a request
description: upload the same documents (WHMIS, safety training, a license...) to the workers of a request after the user confirms which workers get them.
---

# Upload documents to the workers of a request

Documents only go to workers. A candidate applicant has no worker profile; its documents wait until the recruiter converts it to a worker.

The workers of a request are the assigned workers (Booked, Finished, Rejected) plus the applicants that are already workers (Pending, InProgress, Confirmed, Cancelled). One person appears once with every status it has on the request.

## Steps

1. `find_request(numberId)` gives the request id.
2. Pick the section of each file: `certificate` (WHMIS, safety training, courses), `license` (forklift, driver license; ask for number and dates when the file shows them) or `other`. Give each one a short `description` such as `WHMIS`; it is how Sigook detects workers that already have the document. When the section or label is not obvious, ask the user.
3. `preview_request_documents(requestId, documents)`. Show the user:
   - each document with its section and description;
   - the workers as a short table: name, status on the request (`onRequest`), documents they already have (`alreadyHas`), and any `error`;
   - `candidatesSkipped` with names and status, saying they will not get the documents.
4. Ask which workers get the documents. Never assume "all"; the user can say all, only some statuses (e.g. only Booked) or remove names. Repeat back the final list and get an explicit confirmation.
5. `add_request_documents(requestId, documents, workerProfileIds)` with exactly the confirmed workers and the same documents you previewed.
6. Report the totals (`uploaded`, `skipped`, `failed`) and list each failure with its error.

## Rules

- Never call `add_request_documents` without a preview and a worker list the user confirmed in this conversation.
- A change to the documents or to the worker list after the confirmation needs a new confirmation.
- `skipped` means the worker already had a document with the same section and description; nothing was replaced.
- Identification, SIN and resume are personal documents; upload them per worker with `add_worker_document`, never in bulk.
