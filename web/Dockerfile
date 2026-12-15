# RAGBRAI static-site image. Multi-stage: build the Vite app, then serve it with
# nginx. Photos are NOT baked in — they are bind-mounted from the VM at runtime
# (see brporter/shared applications/ragbrai), so this image stays small.
#
# Build context is the web/ directory:  docker build -f web/Dockerfile web

# ---- stage 1: build the frontend ----
FROM node:20-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .
# Vite bakes in index.html, hashed assets, and public/data/ragbrai.json.
# public/photos is excluded via .dockerignore, so dist/ carries no photos.
RUN npm run build

# ---- stage 2: serve with nginx ----
FROM nginx:alpine
COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
