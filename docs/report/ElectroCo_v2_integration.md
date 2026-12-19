# ElectroCo v2 Integration Change Report

## 1. Overview

The ElectroCo integration was updated to support the biller's v2 API. The update introduces the new endpoint structure, updated JSON request and response fields, piaster-based monetary values, and HMAC-SHA256 request signing.

The goal was to make PayLink communicate securely with ElectroCo v2 while preserving the existing biller integration interface.

## 2. API Changes

The integration now uses the following v2 endpoints:

| Operation | Endpoint | Method |
|---|---|---|
| Bill inquiry | `/v2/bills/{meterNo}` | GET |
| Payment | `/v2/payments` | POST |
| Payment re-query | `/v2/payments/{reference}` | GET |

The JSON contract was updated to match the v2 API:

- Inquiry request uses the meter number in the URL.
- Inquiry response includes `meter_no`, `amount_due_piasters`, and `currency_code`.
- Payment request includes `payment_ref`, `meter_no`, and `amount_piasters`.
- Payment response includes `receipt_no` and `payment_status`.

## 3. Monetary Conversion

ElectroCo v2 represents monetary amounts in piasters rather than EGP.

PayLink converts between the two units:

- EGP to piasters: multiply by 100 and round to a whole piaster.
- Piasters to EGP: divide by 100.

This conversion is handled in the ElectroCo integration so the rest of PayLink can continue working with decimal amounts in EGP.

## 4. Request Signing and Security

ElectroCo v2 requires signed HTTP requests.

A new `ElectroCoSigningHandler` was introduced to attach two headers to outgoing requests:

- `X-Timestamp`
- `X-Signature`

The signature uses HMAC-SHA256 with the configured signing secret. The signed message is constructed from:

`METHOD + PATH_AND_QUERY + TIMESTAMP + BODY`

The signing handler is registered in the `HttpClient` pipeline, so requests are signed automatically.

The signing secret is configured through `ElectroCoOptions`, using the `Billers:ElectroCo` configuration section.

The mock ElectroCo service also validates the timestamp and signature for v2 requests.

## 5. Files Changed

| File | Change |
|---|---|
| `src/PayLink.Api/Integrations/ElectroCoClient.cs` | Updated endpoints, v2 JSON contract, and amount conversion. |
| `src/PayLink.Api/Integrations/ElectroCoOptions.cs` | Added signing-secret configuration. |
| `src/PayLink.Api/Integrations/ElectroCoSigningHandler.cs` | Added timestamp and HMAC-SHA256 request signing. |
| `src/PayLink.Api/Program.cs` | Registered the options, signing handler, and configured HTTP client. |
| `src/MockElectroCo/Program.cs` | Added v2 request-signature and timestamp validation. |
| `tests/PayLink.Tests/Integrations/ElectroCoClientTests.cs` | Added or updated tests for the v2 client behavior. |
| `tests/PayLink.Tests/Integrations/ElectroCoSigningHandlerTests.cs` | Added tests for request signing. |

**Verification required before submission:** Run `git diff --name-only` against the commit before and after the ElectroCo v2 change to confirm the exact files changed. The list above describes the files identified in this report and should be checked against that Git diff.

## 6. Testing and Verification

The ElectroCo client and signing handler have dedicated automated tests.

The client tests cover:

- Successful bill inquiry and conversion from piasters to EGP.
- Bill inquiry when the biller returns an error.
- Unreachable biller during inquiry.
- Inquiry timeout when the
