FROM node:22-alpine AS build
WORKDIR /app
ARG GOOGLE_CLIENT_ID=""
ARG API_ORIGIN="http://api:8080"
ENV VITE_GOOGLE_CLIENT_ID=$GOOGLE_CLIENT_ID
ENV API_ORIGIN=$API_ORIGIN
COPY package*.json ./
RUN npm ci
COPY . .
RUN npm run build
ARG APP_VERSION=dev
RUN echo "$APP_VERSION" > dist/version.txt
FROM nginxinc/nginx-unprivileged:stable-alpine
ARG API_ORIGIN="http://api:8080"
ENV API_ORIGIN=$API_ORIGIN
COPY nginx.conf /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
