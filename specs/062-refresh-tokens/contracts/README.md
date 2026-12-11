# Contracts

POST `/api/auth/refresh` `{refreshToken}` returns AuthResponse or 401. POST `/api/auth/logout` `{refreshToken}` returns 204. POST `/api/auth/logout-all` (Bearer) returns 204.
