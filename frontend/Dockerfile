# Node 只在构建时使用，锁文件保证安装与本机一致的依赖版本。
FROM node:26-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
# 浏览器使用的公开地址，在 Vite 构建时写入静态文件。
ARG VITE_API_URL=http://localhost:5051
ENV VITE_API_URL=$VITE_API_URL
RUN npm run build

# Nginx 提供构建后的静态文件，不运行 Vite 开发服务器。
FROM nginx:1.28-alpine AS final
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
