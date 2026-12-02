---
name: send-invitations
title: Invite workers and candidates of nearby cities to a request
description: send the job invitation of a request to workers and candidates of its city and nearby cities whose skills match it.
---

# Invite workers and candidates to a request

The invitation is an email with the job title, rate, city and an "Apply" link. Sigook sends it to the workers and candidates of the agency that:

- live in one of the cities you pass (worker location, candidate city; a candidate without a city counts when its address names the city),
- have at least one skill matching the request job title or job position (catalog aliases count, and a skill contained in the title counts: `Forklift Operator` matches `Forklift Operator - Night`),
- are not marked DNU, have a valid email, did not unsubscribe, and (workers) are not booked on another request, (candidates) did not apply to this request yet.

You decide which cities are near enough. Sigook does not know distances.

## Steps

1. `find_request(numberId)` gives the request id.
2. `preview_invitations(requestId, cityIds: [])` gives the request city, province, job title, job position and the `skillTerms` used. If `skillTerms` look wrong or empty, tell the user before going on.
3. Pick the nearby cities. Base the list on the request city and province:
   - Cities a worker can commute to daily, by car or transit, in about 45 minutes: roughly 30–40 km in a metro area like the GTA, less when the only way is a long highway trip.
   - Keep the same province/state unless the city sits on the border and the commute is real.
   - Rural or small-town requests, an unknown city, a site reachable only by car, or a doubt about including a city: ask the user, showing your proposed list with an approximate distance per city.
   - Always show the list you chose to the user before resolving it, e.g. "Request in Mississauga, ON. Nearby: Brampton (~15 km), Oakville (~20 km), Toronto (~25 km), Milton (~30 km). Add or remove any?"
4. `resolve_cities(cities, countryCode)` with the request city plus the chosen ones. For an `unresolved` entry, take the right `alternatives` item or ask the user; Sigook only invites from cities it has.
5. `preview_invitations(requestId, cityIds)` with every resolved id. Show the user:
   - `skillTerms`, totals and `byCity` counts;
   - the recipients as a short table (name, city, matching skills); for more than 30, show the counts plus the first rows and offer the full list;
   - every `warnings` item. With `canBeSent: false`, explain why and stop.
6. Ask for an explicit confirmation. Only then call `send_invitations(requestId, cityIds)` with exactly the same `cityIds` you previewed.
7. Report that it was queued; the recruitment team gets a Teams message with the counts when the emails go out.

## Rules

- Never call `send_invitations` without a preview the user confirmed in this conversation. It sends real emails, and Sigook blocks a new invitation of the same request for some days.
- To leave out a city after the preview, preview again without it; the send uses the cities, not the list of people.
- A change to the cities after the confirmation needs a new preview and a new confirmation.
