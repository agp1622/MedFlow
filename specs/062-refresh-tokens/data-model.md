# Data Model

`RefreshToken`: UserId, TokenHash (unique), FamilyId, ExpiresAt, RevokedAt, Rotated. Indexed by hash, user and family.
