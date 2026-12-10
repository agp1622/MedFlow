# Research

Decision: 12 hour server tolerance, 10 minute client grace. Rationale: `ScheduledAt` has no timezone and no clinic timezone exists in the model, so a tight UTC check would block legitimate same-day bookings west of UTC. Alternative (add a clinic timezone) is out of scope.
