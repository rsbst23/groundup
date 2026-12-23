# Demo videos (GU-160)

Short videos (1 to 3 minutes) for developers who would build on GroundUp. Project Tracker is the example; every
video says what any application gets. Later instructional videos, and maybe a YouTube channel.

## How they are made
- Scripted Playwright recordings in `apps/ProjectTracker/ProjectTracker.Web/demo/`, separate from the e2e tests. One
  command per video; re-recorded after a UI change.
- 1920x1080. Slowed pacing; a pause on what matters.
- Title cards, captions and highlights drawn into the recorded page; code slides (real GroundUp code, highlighted)
  and Swagger for the developer side.
- Narration with a free Edge neural voice; `ffmpeg-static` joins the pieces (one per browser, so per person and app)
  and the voice. Both are npm dev packages: nothing is installed on the machine.
- Each video creates the world it shows (new people and organization), so it runs on any dev environment.
- Videos go to `demo/videos/` (git-ignored).

## Every video's shape
1. **The problem**, in general terms (any application).
2. **Project Tracker shows it.**
3. **What a developer writes** to get it, on a code slide.
4. **Where else it fits.**
5. End card: GroundUp, and the next video.

## Narration style
Plain, spoken English for developers: short sentences, no marketing words, real names of types and methods. About
140 words a minute.

## The series
1. What GroundUp is (framework, modular packages, API or SDK)
2. Multitenancy
3. Standard and enterprise organizations, in two parts (the pilot, GU-161): 3a creating one, 3b the company's own sign-in
4. Auth flows (sign-up, invitations and join links, enterprise sign-in, several organizations)
5. Roles, policies and permissions, and where they are enforced
6. Requests, responses and errors (OperationResult, error codes, field errors, correlation IDs)
7. Lists: filtering, sorting, paging, search
8. Access per scope
9. Cascading settings
10. Sign-in keys
11. Events and the outbox
12. Audit
13. Object-level security (script written: `13-object-level-security.md`)
14. Observability
