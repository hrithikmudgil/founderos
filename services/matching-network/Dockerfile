# matching-network (Go). Build context: services/matching-network.
#   docker build services/matching-network

FROM golang:1.24-alpine AS build
WORKDIR /src
# Module download first, cached until go.mod or go.sum change.
COPY go.mod go.sum ./
RUN go mod download
COPY cmd/ cmd/
COPY internal/ internal/
RUN CGO_ENABLED=0 GOOS=linux go build -trimpath -ldflags="-s -w" -o /out/matching-network ./cmd/server

# Alpine runtime (not scratch): CA certificates (in the base image), a non-root user and busybox wget for the health check.
FROM alpine:3.22 AS runtime
RUN adduser -D -H -u 10001 app
COPY --from=build /out/matching-network /usr/local/bin/matching-network
USER app
ENV HTTP_PORT=8085
EXPOSE 8085
HEALTHCHECK --interval=5s --timeout=3s --start-period=10s --retries=12 \
  CMD wget -q -O /dev/null http://127.0.0.1:8085/readyz || exit 1
ENTRYPOINT ["/usr/local/bin/matching-network"]
