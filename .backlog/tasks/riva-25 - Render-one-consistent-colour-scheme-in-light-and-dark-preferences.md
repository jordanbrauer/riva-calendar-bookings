---
id: RIVA-25
title: Render one consistent colour scheme in light and dark preferences
status: To Do
assignee: []
created_date: '2026-11-27T14:11:00Z'
labels:
  - frontend
milestone: m-3
dependencies:
  - RIVA-22
type: bug
ordinal: 25000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Found during the RIVA-17 manual walkthrough: with the OS in dark mode the page mixes both palettes. Every component carries dark: variants (13 in App.vue, 30 in BookingForm.vue, and so on), but the page-level scheme was never wired: the Razor body and the App root have no background, so dark panels float on a white page; the h1 darkens its text to near-white on that white page; and no color-scheme is declared anywhere, so native date/time/select controls are painted with the browser's light chrome while the CSS gives them dark backgrounds. The owner chose to support both schemes properly, following the system preference, rather than removing one palette.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 With a dark preference, the page background and every surface MUST render in the dark palette with no light page or panel visible behind them.
- [ ] #2 With a light preference, the same UI MUST render entirely in the light palette with no dark surfaces visible.
- [ ] #3 Native date, time and select controls MUST follow the effective scheme so their text and picker chrome stay legible against the control background.
- [ ] #4 Headings, body text, form labels, field errors, conflict messages and notices MUST keep sufficient contrast in both schemes.
- [ ] #5 A test MUST pin the scheme declaration and the page-level background so removing either fails the suite.
- [ ] #6 The existing frontend tests MUST still pass and the API contract MUST NOT change.
<!-- AC:END -->
