Claro. Montei já no formato de **contexto inicial para o Codex**, com MVP bem definido e sem deixar ele inventar complexidade desnecessária.

# Orçaí — MVP Development Plan

## Product

**Name:** Orçaí  
**Company:** JKLG Labs  
**Tagline:** Crie. Envie. Aprove. Receba.

Orçaí is a SaaS platform for freelancers, service providers and small businesses to create professional quotes, send them to customers, receive online approval and manage payment/collection.

The main goal is to replace informal quotes created using Word, Excel, PDFs and WhatsApp messages with a simple professional workflow.

Core flow:

**Customer → Quote → Share → Approval → Charge → Payment**

---

## MVP Goals

The first version must allow a business to:

1. Create an account and business profile.
2. Register customers.
3. Register reusable products/services.
4. Create professional quotes.
5. Add multiple items to a quote.
6. Calculate subtotal, discount and total automatically.
7. Generate a professional quote view/PDF.
8. Generate a public secure link for the customer.
9. Share the quote through WhatsApp.
10. Allow the customer to approve or reject the quote without creating an account.
11. Convert an approved quote into a charge.
12. Register payment status.
13. Display a simple dashboard with business metrics.

Do not overengineer the MVP.

---

# Technology Stack

## Backend

- .NET 10
- ASP.NET Core Web API
- C#
- Entity Framework Core
- PostgreSQL
- FluentValidation
- JWT authentication
- OpenAPI / Swagger
- xUnit
- Docker

Architecture should follow pragmatic Clean Architecture principles without unnecessary abstraction.

Suggested projects:

- Orcai.Api
- Orcai.Application
- Orcai.Domain
- Orcai.Infrastructure
- Orcai.Tests

Use dependency injection and async APIs.

---

## Frontend

- React
- TypeScript
- Vite
- Material UI
- React Router
- TanStack Query
- React Hook Form
- Yup or Zod

The application must be responsive and mobile-first because many users will access it from their phones.

Visual identity:

- Background: black / very dark green
- Primary: vivid green
- Secondary: white
- Style: clean, modern SaaS
- Brand: Orçaí by JKLG Labs

---

# Main Domain Entities

## User

- Id
- Name
- Email
- PasswordHash
- CreatedAt

## Business

- Id
- OwnerId
- Name
- Document
- Email
- Phone
- WhatsApp
- LogoUrl
- Address
- CreatedAt

The system must be designed as multi-tenant from the beginning.

BusinessId should define tenant ownership for business data.

## Customer

- Id
- BusinessId
- Name
- Document
- Email
- Phone
- WhatsApp
- Address
- Notes
- CreatedAt

## ProductService

- Id
- BusinessId
- Name
- Description
- Unit
- UnitPrice
- Active
- CreatedAt

## Quote

- Id
- BusinessId
- CustomerId
- Number
- Status
- IssueDate
- ExpirationDate
- Subtotal
- Discount
- Total
- Notes
- PublicToken
- CreatedAt
- UpdatedAt

Quote statuses:

- Draft
- Sent
- Viewed
- Approved
- Rejected
- Expired

## QuoteItem

- Id
- QuoteId
- ProductServiceId (optional)
- Description
- Quantity
- UnitPrice
- Discount
- Total

Items must store their own description and price snapshot so changing a ProductService later does not modify historical quotes.

## Charge

- Id
- BusinessId
- QuoteId
- CustomerId
- Amount
- DueDate
- Status
- PaymentMethod
- PaidAt
- CreatedAt

Charge statuses:

- Pending
- Paid
- Overdue
- Cancelled

Payment methods initially:

- Pix
- Cash
- BankTransfer
- CreditCard
- Other

For the first MVP, payment can be manually marked as paid.

Real Pix/payment-provider integration should be implemented in a later phase.

---

# Main Screens

## Public

### Landing Page

Hero:

**Ainda faz orçamento no Word ou Excel?  
Faz no Orçaí.**

Subtitle:

Crie orçamentos profissionais em minutos, envie pelo WhatsApp, receba a aprovação do cliente e organize suas cobranças.

CTA:

**Comece agora**

### Login

### Register

---

# Authenticated Application

Desktop should use sidebar navigation.

Mobile should use bottom navigation where appropriate.

Navigation:

- Dashboard
- Orçamentos
- Clientes
- Produtos/Serviços
- Cobranças
- Configurações

---

# Dashboard

Display:

- Total quoted this month
- Approved amount
- Pending amount
- Received amount
- Number of quotes
- Approval rate

Also display recent quotes.

Primary CTA:

**+ Novo orçamento**

---

# Quotes

Quote listing should support:

- Search
- Customer filter
- Status filter
- Date filter

Columns/cards:

- Number
- Customer
- Date
- Total
- Status
- Actions

Actions:

- View
- Edit
- Duplicate
- Share
- Download PDF
- Delete draft

---

# Create Quote

Workflow should be extremely fast.

1. Select/create customer.
2. Add products/services.
3. Enter quantity and price.
4. Add optional discount.
5. Define expiration date.
6. Add notes.
7. Preview.
8. Save.
9. Send/share.

Automatically calculate totals.

---

# Public Quote Page

Example route:

`/q/{publicToken}`

No authentication required.

Display:

- Business logo
- Business information
- Quote number
- Customer
- Items
- Quantities
- Prices
- Total
- Expiration
- Notes

Actions:

**Aprovar orçamento**

**Recusar orçamento**

Approval should record:

- Date/time
- Quote status

The public token must be unpredictable and must not expose internal IDs.

---

# WhatsApp Sharing

Generate a WhatsApp message such as:

Olá, {CustomerName}!

Preparei seu orçamento no valor de {Total}.

Você pode visualizar e aprovar aqui:

{PublicQuoteUrl}

Orçaí

Use WhatsApp deep links initially.

Do not implement WhatsApp Business API in the first MVP.

---

# Quote PDF

Generate a professional PDF containing:

- Business logo
- Business information
- Customer information
- Quote number
- Issue date
- Expiration date
- Items
- Quantities
- Unit prices
- Total
- Notes
- Quote status

PDF design should follow the Orçaí branding.

---

# Security

Implement:

- Password hashing
- JWT authentication
- Tenant isolation using BusinessId
- Authorization checks
- Secure public quote tokens
- Input validation
- Global exception handling
- HTTPS-ready configuration
- Rate limiting on public endpoints where appropriate
- Audit-friendly timestamps

Never trust BusinessId coming directly from the client for authorization.

Resolve tenant/business ownership from the authenticated user.

---

# Initial API

Suggested endpoints:

### Auth

POST /api/auth/register  
POST /api/auth/login

### Business

GET /api/business  
PUT /api/business

### Customers

GET /api/customers  
GET /api/customers/{id}  
POST /api/customers  
PUT /api/customers/{id}  
DELETE /api/customers/{id}

### Products

GET /api/products  
POST /api/products  
PUT /api/products/{id}  
DELETE /api/products/{id}

### Quotes

GET /api/quotes  
GET /api/quotes/{id}  
POST /api/quotes  
PUT /api/quotes/{id}  
DELETE /api/quotes/{id}

POST /api/quotes/{id}/send  
POST /api/quotes/{id}/duplicate

GET /api/quotes/{id}/pdf

### Public Quote

GET /api/public/quotes/{token}

POST /api/public/quotes/{token}/approve  
POST /api/public/quotes/{token}/reject

### Charges

GET /api/charges  
POST /api/charges  
GET /api/charges/{id}

POST /api/charges/{id}/mark-paid

### Dashboard

GET /api/dashboard/summary

---

# Database

Use PostgreSQL migrations through EF Core.

Important indexes:

- BusinessId
- CustomerId
- Quote Number
- Quote Status
- PublicToken
- CreatedAt
- Charge Status

Use UUIDs/Guid as primary identifiers.

Quote numbers should be sequential per business and human-readable, for example:

ORC-000001  
ORC-000002

---

# Docker

Provide Docker support for local development.

Services:

- API
- PostgreSQL
- Frontend

Provide docker-compose.yml.

The complete project should be executable locally with minimal setup.

---

# Testing

Prioritize tests for business-critical behavior:

- Quote total calculation
- Discounts
- Quote approval
- Invalid/expired quote approval
- Tenant isolation
- Quote status transitions
- Charge creation
- Mark payment as paid

Do not spend excessive MVP development time testing trivial CRUD operations.

---

# Development Order

Implement vertically instead of building every layer upfront.

### Phase 1 — Foundation

Repository structure  
Backend solution  
React application  
PostgreSQL  
Docker  
Authentication  
Business/tenant model

### Phase 2 — Customers & Services

Customer CRUD  
Product/service CRUD

### Phase 3 — Quotes

Quote creation  
Quote items  
Calculations  
Quote listing  
Quote details  
Editing

### Phase 4 — Customer Experience

Public quote URL  
Quote preview  
Approve/reject  
WhatsApp sharing  
PDF

### Phase 5 — Collections

Create charge from approved quote  
Payment status  
Mark as paid  
Charge listing

### Phase 6 — Dashboard

KPIs  
Recent quotes  
Pending charges

### Phase 7 — Polish

Responsive UI  
Loading/error states  
Validation  
Security review  
Tests  
Docker/deployment configuration

---

# Future Features — DO NOT implement yet

Keep architecture compatible with these features but do not build them in the MVP:

- Real Pix integration
- Mercado Pago / Asaas / Stripe
- WhatsApp Business API
- Automatic payment reminders
- Recurring charges
- Electronic signatures
- Invoice/NFS-e integration
- CRM pipeline
- Team members
- Multiple business accounts
- Subscription plans
- AI-generated quote descriptions
- Mobile application
- Advanced analytics

---

# UX Principle

The main competitive advantage must be simplicity.

A new user should be able to register and send the first professional quote in less than 5 minutes.

Creating a quote should require as few clicks as possible.

The product should feel significantly easier than using an ERP.

---

# First Codex Task

Start by analyzing this specification and proposing the repository structure and implementation plan.

Then scaffold the solution with:

- .NET backend
- React + TypeScript frontend
- PostgreSQL
- Docker Compose
- Initial domain entities
- EF Core configuration
- Authentication foundation

Do not implement the entire application at once.

Work incrementally, keep the solution compiling/running after each major step, and explain important architectural decisions before introducing unnecessary complexity.

Um ponto importante: **eu manteria Pix real, WhatsApp API e assinatura eletrônica fora da primeira sprint**. Primeiro fazemos o ciclo completo funcionar manualmente e colocamos o Orçaí utilizável; depois automatizamos pagamento e comunicação. Isso reduz bastante o tempo até termos algo que já dá para mostrar e vender.