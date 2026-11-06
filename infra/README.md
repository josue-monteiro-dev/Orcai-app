# Orçai Azure infrastructure

This Bicep scaffold targets the approved MVP deployment in `East US 2`:

- Azure Container Apps for the public React/Nginx frontend and internal .NET API.
- Azure Container Registry Basic with managed-identity image pulls.
- Azure Database for PostgreSQL Flexible Server with TLS-required connection string.
- Key Vault, Log Analytics, and mandatory AppOnboard session tags.

`main.parameters.json` contains only non-secret values. Supply `postgresAdminPassword` and `jwtKey` at deployment time through secure parameters. The default container images are placeholders for phase 1; the deploy phase must build and push the repository Dockerfiles before switching the apps to the real images.

The PostgreSQL `AllowAzureServices` firewall rule is a deliberate MVP tradeoff because the first scaffold does not provision a VNet-integrated Container Apps environment. Tighten this with private networking before production customer traffic.
