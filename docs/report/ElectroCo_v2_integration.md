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

*Verify this list against `git diff --name-only` before submission.*

## 6. Testing and Verification

The signing handler and ElectroCo client have dedicated automated tests.

A live local mock inquiry was also performed:

- Mock ElectroCo service: `http://localhost:5162`
- PayLink API: `http://localhost:5056`
- Test meter number: `12345`
- Result: successful inquiry returning an amount of 350 EGP.

This verified the HTTP integration, request signing, mock signature validation, and piaster-to-EGP conversion.

Payment and payment re-query were not confirmed through the same live test.

### Current CI test issue

The Release test run currently reports one failing test:

`ElectroCoClientTests.Inquire_WhenBillerIsUnreachable_ReturnsFailed`

The test expects `Failed`, but the implementation returns `Timeout`.

The same mismatch was reproduced locally. This is an outstanding test/behavior contract mismatch and should be resolved before reporting the full test suite as passing.

## 7. Conclusion

The ElectroCo integration has been updated for API v2, including its new endpoints and JSON contract, piaster-based amounts, and HMAC-SHA256 request authentication.

The local mock inquiry confirmed that the signed v2 inquiry flow works successfully. The remaining work is to resolve the unreachable-biller test expectation and verify payment and re-query behavior before considering the entire v2 integration fully validated.
