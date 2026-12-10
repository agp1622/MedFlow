# Research

The limit is read from IConfiguration at request time (not at startup) so a test host can override it; environment variables set in the test factory constructor are read too early for per-class overrides.
