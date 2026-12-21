# Tasks: Email verification and the sign-up window (GU-74, GU-75)

Spec: `spec.md`. One PR.

- [x] 1. The sign-up window and the rule
  - [x] 1.1 `AuthOptions.FlowStateExpirationMinutes` defaults to 30; the test host and Project Tracker development settings use 30; the web's `FLOW_EXPIRED` message says 30 minutes
  - [x] 1.2 Unit tests: the default, the flow state's lifetime and the `AuthState` cookie's expiry; the existing tests use the default
  - [x] 1.3 Integration test: `POST /auth/signup` saves a 30-minute flow state and cookie
  - [x] 1.4 ARCHITECTURE.md: the email verification section and the cookie table
  - [x] 1.5 TESTING.md Troubleshooting row; the API guide's Part 13
  - [x] 1.6 All suites green (GroundUp unit and integration, Project Tracker unit and integration, Vitest, e2e)
  - [x] 1.7 Jira comments on GU-74 and GU-75
  - **Stop: Rob reviews. Open the PR.**
