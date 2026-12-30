# Website Assistant (Chatbot)

Anonymous AI assistant on the public sites: the Covenant.Web marketing site (`ChatSite.Covenant = 1`)
and the Sigook.Web landing (`ChatSite.Sigook = 2`). It guides two kinds of visitors and hands the
result to a person; it never closes a deal or promises a job.

## Visitor flows

| Visitor | What the assistant collects | Outcome |
|---------|-----------------------------|---------|
| Company that needs staff | Company name, contact name and email, position, number of workers, city; optional industry, phone, start date, schedule, work address | A lead email to the notification mailbox of the site, or a `PendingReview` request when the visitor is recognized as an existing client (see `REQUEST_STATE_MANAGEMENT.md`) |
| Person looking for work | Job wanted and city; full name, email and city to register; optional phone, skills, vehicle, resume (PDF or Word) | A candidate queued through the same path as the website "Apply Now" form, applied to one open position when the visitor chose it |

Each conversation produces at most one company outcome and one candidate outcome. The visitor
confirms the details in the chat before anything is sent.

Every text the assistant is given lives in `Covenant.Core.BL/Services/Chats/Prompts/chat-prompt.md`,
embedded in the assembly and split into `## name` sections: the introduction and names of each site
(`covenant.*`, `sigook.*`), the `instructions`, the resume notes (`resume.read`, `resume.unread`), the
outcomes (`outcomes`, `outcomes.company-lead`, `outcomes.candidate`) and the `today` line.
`ChatSystemPrompt` only fills the `{placeholders}` and joins the sections; a missing section or an
unknown placeholder fails the unit tests. Changing the prompt is a code change and ships with a
release.

Tool calls and their results are not kept in the conversation history, so on every turn the system
prompt lists the outcomes already recorded on the conversation (`CompanyLeadSubmittedAt`,
`CandidateSubmittedAt`) as done. The assistant never sends them again nor revisits them, and once
the visitor thanks it or says goodbye it answers with one short closing line.

## Rules

- **The assistant speaks as the site it is on.** On Covenant.Web it is the Covenant Group assistant
  and names the Covenant team (Sigook is presented as its platform). On the Sigook landing it is the
  Sigook assistant, names the Sigook team and never mentions Covenant. The site comes from the
  conversation (`ChatConversation.Site` → `ChatSystemPrompt.SystemFor`); tool texts say only "the team".
- **The assistant never reveals whether a company is a client**, nor its roles, rates, locations or
  people. Client recognition runs on the server inside the tool and the model only receives a
  generic result.
- **Client recognition** only considers active companies of master agencies (`AgencyType.Master`),
  in this order: contact email, email domain (public mailbox domains excluded), company name
  (similar names accepted). When several companies match, the city and then the work address single
  one out; if they do not, the lead goes by email instead of creating a request.
- **Open positions and pay** come only from the job search tool, which lists the same open requests
  as the public job board. The assistant states no other facts about prices, markups or timelines.
- **A job seeker is always saved as a Candidate, never as a Worker**, even when they ask to register as
  a worker. The assistant says that this does not create an app account, avoids the word "candidate",
  and gives the link to `https://www.sigook.com/register-worker` to whoever wants an account. When the
  email already belongs to a Worker or Candidate, that record is applied to the chosen position; without
  a position nothing is saved and Teams gets an error notice. The phone is optional but asked for twice,
  because a Candidate without one cannot be converted to a Worker.
- **Job search**: the tool filters by province or state only, and the model picks the positions that
  fit by meaning, so typos, synonyms and other languages do not hide a position. The job title only
  orders the results (closest titles first, then newest). When the place has none, the tool returns
  the number of open positions per province or state.
- **Public job board search** (`GET api/website/jobs`, `JobSearchService`): title and location
  tolerate small typos (one edit in words of 5 to 8 letters, two in longer ones, none in shorter
  words or numbers), and the location also accepts the province or state code (`Miami, FL`). Exact
  title matches come first.
- **Sensitive data** (SIN/SSN, date of birth, bank details, immigration documents) is never asked
  for; the widget tells the visitor not to share it.
- **Resume**: stored as a blob in the `files` container. A PDF is read automatically so the
  assistant can confirm the details instead of asking again; a Word file is stored but not read. The
  text read from a resume is treated as data, never as instructions.
- **Language**: the assistant answers in the visitor's language (English, French or Spanish).

## Limits

| Limit | Value | Where |
|-------|-------|-------|
| Human check | reCAPTCHA before the conversation starts | `CaptchaFilter` |
| Conversations started | 10 per client IP per 10 minutes | `chat-start` rate limit |
| Messages | 60 per client IP per 10 minutes | `chat-message` rate limit |
| Resume uploads | 5 per client IP per 10 minutes | `chat-resume` rate limit |
| Messages per conversation | 30 (`ChatConfiguration:MaxUserMessages`) | `ChatService` |
| Message length | 2000 characters (`ChatConfiguration:MaxMessageLength`) | `ChatService` |
| Positions per job search | 40 (`ChatConfiguration:MaxSearchJobs`) | `ChatCandidateService` |
| Kill switch | `ChatConfiguration:Enabled` (API) and the widget flag of each site | see below |

The conversation id lives only in the browser's memory: reloading the page starts a new conversation.

## Retention

Conversations are personal data and are deleted by the daily `DeleteExpiredChats` job
(Sigook.Functions timer `0 0 2 * * *` → `POST api/jobs/scheduletasks/DeleteExpiredChats` →
`ChatRetentionService`), counted from the last activity of the conversation (`UpdatedAt`):

| Conversation | Deleted after | Setting |
|--------------|---------------|---------|
| Without outcome (no lead, request or candidate) | 30 days | `ChatConfiguration:RetentionDaysWithoutOutcome` |
| With outcome | 90 days | `ChatConfiguration:RetentionDaysWithOutcome` |

Messages are deleted with their conversation. The resume blob is deleted too unless the conversation
sent a candidate application: from then on the file belongs to the candidate. Requests and
candidates created from a conversation are kept; a request only loses its link to the conversation.
The widget states the 90-day maximum in its consent note.

## Models and cost

| Use | Setting | Deployment |
|-----|---------|------------|
| Conversation | `ChatConfiguration:ChatModel` | `claude-sonnet-5-5` |
| Resume reading (PDF) | `ChatConfiguration:ResumeModel` | `claude-haiku-5-5` |

Both are deployments of the Microsoft Foundry resource `sigook-ai` (resource group `SigookAI`,
hosted on Azure); the setting value is the deployment name. Every model call logs
`Chat model usage` with the model and its input, cache-read, cache-write and output tokens, which is
the source for cost and cache-hit analysis in Application Insights. The resource group has a monthly
budget alert (`sigook-ai-monthly`).

## Switching it on

| Piece | Setting |
|-------|---------|
| API | `ChatConfiguration__Enabled=true` and the Key Vault secret `{env}-api--ChatConfiguration--ApiKey` |
| Covenant.Web widget | `VITE_CHAT_ENABLED=true` at build time |
| Sigook.Web widget (landing layout only) | `VUE_APP_CHAT_ENABLED=true` at build time |

With the API switched off the endpoints answer that the assistant is unavailable; with a widget flag
off that site does not render the launcher.
