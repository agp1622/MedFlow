# Contracts

GET `/health` and `/health/ready` return `{status, checks:[{name,status}]}`; `/health/ready` is 503 when `Unhealthy`.
