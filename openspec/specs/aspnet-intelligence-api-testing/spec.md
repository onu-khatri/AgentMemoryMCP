# aspnet-intelligence-api-testing Specification

## Purpose

Let the AspNetIntelligence `execute_api` capability exercise APIs that accept multipart/form and form-urlencoded requests and reliably return every kind of API response — JSON, text, binary data, multipart, files, and streams — without corrupting or truncating content.

## Requirements

### Requirement: Structured API request body with multipart and form support
`ExecuteApi` SHALL accept a structured request body consisting of a body content type and an ordered list of parts, where each part carries a name, an optional value, an optional file name, an optional file content type, and optional base64 content. When parts are supplied, `ExecuteApi` SHALL build `multipart/form-data` content (with a generated boundary) or `application/x-www-form-urlencoded` content from those parts and the body content type. When parts are not supplied, a non-empty JSON string body SHALL remain supported and sent as `application/json` unless an explicit body content type is supplied. A GET request SHALL never send a request body.

#### Scenario: Multipart file upload
- **WHEN** a POST request supplies parts that include a file part with a file name and file content type
- **THEN** the target receives a `multipart/form-data` request with a boundary, and the file part carries its name, file name, and file content type

#### Scenario: Form-urlencoded request
- **WHEN** a request supplies name/value parts with an `application/x-www-form-urlencoded` body content type
- **THEN** the target receives a form-urlencoded request whose fields match the supplied part names and values

#### Scenario: JSON string body remains supported
- **WHEN** a request supplies a JSON string body and no parts
- **THEN** the target receives an `application/json` request with that body, matching the previous behavior

#### Scenario: GET never sends a body
- **WHEN** a GET request supplies a body or parts
- **THEN** no request body is sent

### Requirement: Structured response envelope with result-kind discrimination
`ExecuteApi` SHALL classify each executed response into a result kind of `json`, `text`, `data`, `multipart`, `files`, or `stream`. The result SHALL report the response content type and the result-kind discriminator. JSON and plain-text responses SHALL return their content inline as text. Binary (`data`), `multipart`, `files`, and `stream` responses SHALL be written to files and returned with file paths and metadata rather than a lossy text body.

#### Scenario: JSON response stays inline
- **WHEN** the target returns `application/json`
- **THEN** the result kind is `json` and the response body is returned inline as text

#### Scenario: Text response stays inline
- **WHEN** the target returns `text/plain`
- **THEN** the result kind is `text` and the response body is returned inline as text

#### Scenario: Binary response is written to a file
- **WHEN** the target returns binary content such as `application/octet-stream`
- **THEN** the result kind is `data`, the bytes are written to a file with a matching extension, and the result returns the file path with metadata

#### Scenario: Multipart response is parsed
- **WHEN** the target returns a `multipart/*` response
- **THEN** the result kind is `multipart`, and each part is returned with its name, file name, content type, headers, size, and content

#### Scenario: File attachment response
- **WHEN** the target returns a single file attachment described by `Content-Disposition`
- **THEN** the result kind is `files`, the file is written with its file name and extension, and the result returns the file path with metadata

#### Scenario: Stream response
- **WHEN** the target returns a streamed response such as `text/event-stream` or a chunked stream
- **THEN** the result kind is `stream`, the bounded content is written to a file, and the result reports the file path with truncation metadata

### Requirement: Response files written to a configured output directory
The MCP host service settings SHALL provide a configurable response output directory. When a response requires file output (`data`, `multipart`, `files`, or `stream`), `ExecuteApi` SHALL write the file or files into that directory with the correct data and a file extension derived from the response content type or file name, and return the resulting path or paths plus metadata. When the output directory is not configured, `ExecuteApi` SHALL fail with a clear configuration error and SHALL NOT write any file.

#### Scenario: Output directory is configured
- **WHEN** a binary, multipart, file, or stream response is received and the output directory is set
- **THEN** the file or files are created in that directory with the correct bytes and extension, and the paths are returned

#### Scenario: Output directory is not configured
- **WHEN** a response requiring file output is received and the output directory is unset
- **THEN** `ExecuteApi` returns a clear configuration error and writes no file anywhere

### Requirement: Preserved request metadata and execution policy
`ExecuteApi` SHALL preserve the existing request-side `ContentType` and `HasBody` semantics in the result and SHALL expose response content type and result kind in separate response fields without repurposing the request fields. GET SHALL send no body; DELETE SHALL remain forbidden; POST, PUT, and PATCH requests, including multipart and form requests, SHALL continue to require `Sql:TestDatabaseConfirmed=true` before dispatch. Response reading SHALL remain bounded by `ResponseMaxBytes` and the truncation flag SHALL be preserved.

#### Scenario: Request metadata remains request-scoped
- **WHEN** a JSON request body is previewed or executed
- **THEN** the result's request content type remains `application/json` and its body-present flag remains true, while response metadata is reported in separate response fields

#### Scenario: Multipart mutation requires a confirmed test database
- **WHEN** a multipart POST, PUT, or PATCH is requested while `Sql:TestDatabaseConfirmed` is false
- **THEN** the call is rejected with a test-database-not-confirmed error before any dispatch

#### Scenario: Large response is truncated
- **WHEN** a response exceeds `ResponseMaxBytes`
- **THEN** only the bounded content is returned or written and the truncation flag is true
