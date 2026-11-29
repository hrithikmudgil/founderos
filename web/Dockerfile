# web (Vue 3 + Vite). Build context: web/.
#   docker build --build-arg VITE_API_BASE_URL=http://localhost:8080 web
# The gateway URL is compiled into the bundle (Vite reads VITE_* at build time). The browser calls it,
# so it must be the address the browser sees (the published gateway port), not the Compose service name.

FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
ARG VITE_API_BASE_URL=http://localhost:8080
ENV VITE_API_BASE_URL=${VITE_API_BASE_URL}
RUN npm run build

# Static files served by nginx as a non-root user on port 5173 (the same port as the Vite dev server,
# so CORS_ORIGINS=http://localhost:5173 works unchanged).
FROM nginxinc/nginx-unprivileged:1.27-alpine AS runtime
COPY deploy/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 5173
HEALTHCHECK --interval=5s --timeout=3s --start-period=5s --retries=12 \
  CMD wget -q -O /dev/null http://127.0.0.1:5173/healthz || exit 1
