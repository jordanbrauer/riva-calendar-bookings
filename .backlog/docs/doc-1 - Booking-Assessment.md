---
id: doc-1
title: Booking Assessment
type: specification
created_date: '2026-11-27T16:25:00Z'
updated_date: '2026-11-27T16:25:00Z'
---
# Senior Full Stack Developer

Take-home assessment: Prevent Double Bookings

---

**Backend:** ASP.NET Core 8 or later.

**Frontend:** JavaScript/jQuery, Vue.js, or any frontend framework.

**Database:** Your choice of persistent database.

## The problem

Build a small app for booking meeting rooms. Two people may try to book the same room at the same time.

Your system must prevent overlapping bookings, even when both requests arrive together.

## What to build

- Seed three meeting rooms and show their bookings for a selected day.
- Let a user book a room with a name, start time, and end time.
- Let a user cancel a booking so its time becomes available again.
- Expose all application actions through API endpoints, including listing rooms, retrieving bookings, creating
bookings, and cancelling bookings. The frontend must use these endpoints.
- Show clear validation errors and a useful message when a room is already booked.
- For the same room, active bookings must never overlap. Enforce this on the backend, including
simultaneous requests.
- If two overlapping requests arrive together, exactly one should succeed.
- Adjacent bookings are allowed: 10:00-11:00 and 11:00-12:00 do not overlap. Different rooms can be
booked at the same time.
- Reject an end time that is not after the start time. Use UTC throughout, label it in the UI, and limit bookings
to one calendar day.

**Example:** Room A is booked from 10:00 to 11:00. A request for 10:30-11:30 must fail; a request for
11:00-12:00 may succeed.

## Testing requirements

Write integration tests covering all API actions. Verify database results for overlapping and adjacent
bookings, invalid times, and booking a cancelled slot. Include a test that sends two competing API requests
concurrently and verifies that exactly one succeeds and only one booking is saved. Include one frontend
interaction test.

## Scope and submission

Keep the UI simple. No login, recurring bookings, notifications, or deployment required. The app must run
locally without paid services.

Share a Git repository with setup and test commands, sample data, and a short README explaining your
concurrency approach, tradeoffs, and what you would improve next. Libraries and AI tools are allowed;
disclose their use and be ready to explain your code.
