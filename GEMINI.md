---
description: Workspace communication guidelines for Naval Wargame
---

# Communication & Workflow Guidelines

- **Plain-English Summary After Every Phase or Feature:** Whenever you finish implementing a phase, slice, or feature, include a concise **Plain-English Summary** section explaining what the game can now do in everyday gameplay and simulation terms (avoiding code jargon and file lists in that section), in addition to the technical file/verification summary.
- **Ask to Commit & Push to GitHub After Every Phase:** Whenever you finish implementing and verifying a phase, slice, or feature, explicitly ask the user if they are ready to commit the changes and push to GitHub (`origin/main`). Once the user confirms, stage the relevant files cleanly (never blind `git commit -a` or temp/capture clutter), commit with a clear message, and push to GitHub.
