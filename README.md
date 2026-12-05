# Store Management

Store Management là monorepo cho hệ thống quản lý cửa hàng, gồm các backend service .NET và giao diện web Next.js.

## Thành phần

- **Identity**: đăng nhập, phiên làm việc, người dùng, vai trò và quyền.
- **Organization**: quản lý tenant, tổ chức, chi nhánh, kho, điểm bán và thành viên.
- **API Yarn Gateway**: reverse proxy YARP, nhận request tại cổng `5100` và chuyển tiếp đến các API.
- **Web client**: Next.js App Router, TypeScript và Tailwind CSS; gọi backend qua gateway và BFF.
- **BuildingBlocks**: các thư viện .NET dùng chung cho service.

## Cấu trúc repository

```text
src/
├── BuildingBlocks/              # Thư viện backend dùng chung
├── Clients/store-management/    # Web client Next.js
├── Services/
│   ├── ApiYarnGateway/          # Reverse proxy
│   ├── Identity/                # API, application, domain, persistence, infrastructure, tests
│   └── Organization/            # API, application, domain, persistence, infrastructure, tests
└── StoreManagement.slnx
docs/                            # Tài liệu kiến trúc và vận hành
docker-compose.yml               # Cấu hình chạy các service và hạ tầng cục bộ
```

## Yêu cầu

- .NET SDK 8
- [Bun 1.4.3](https://bun.sh/)
- Docker Compose nếu chạy toàn bộ backend và cơ sở dữ liệu bằng container

## Chạy backend

Đặt `SERVICE_AUTHENTICATION_KEY` và `JWT_SECRET_KEY` trong file `.env` ở thư mục gốc (mỗi giá trị ít nhất 32 ký tự). Sau đó khởi động SQL Server, Redis, RabbitMQ, MongoDB, các API và gateway:

```bash
docker compose up --build
```

Gateway dùng địa chỉ `http://localhost:5100`. Các API cũng có thể chạy riêng bằng .NET SDK:

```bash
dotnet run --project src/Services/Identity/Identity.Api/Identity.Api.csproj
dotnet run --project src/Services/Organization/Organization.Api/Organization.Api.csproj
dotnet run --project src/Services/ApiYarnGateway/ApiYarnGateway.csproj
```

Identity và Organization giao tiếp nội bộ bằng gRPC với service key; REST cho web/gateway giữ nguyên. Local dùng cổng gRPC 5169 (Identity) và 5103 (Organization). Khi chạy API bên ngoài Compose, cần cấu hình service key, JWT dùng chung, các dịch vụ phụ thuộc và connection string tương ứng; xem [cấu hình giao tiếp module](docs/organization-ownership-cutover.md). Compose cung cấp giá trị phát triển mặc định; có thể ghi đè `IDENTITY_DB_CONNECTION` và `ORGANIZATION_DB_CONNECTION` trong file `.env` ở thư mục gốc. Cần áp dụng migration cho cơ sở dữ liệu trước khi gọi các endpoint cần lưu trữ dữ liệu.

## Chạy web client

```bash
cd src/Clients/store-management
bun install --frozen-lockfile
cp .env.local.example .env.local
```

Đặt `IDENTITY_API_URL=http://localhost:5100` để web client gọi gateway. Tạo giá trị riêng cho `IDENTITY_COOKIE_ENCRYPTION_KEY` bằng lệnh sau rồi lưu vào `.env.local`:

```bash
node -e "console.log(require('node:crypto').randomBytes(32).toString('base64'))"
```

Khởi động web client:

```bash
bun run dev
```

Mở `http://localhost:3000` để truy cập ứng dụng. Tài liệu chi tiết về giao diện nằm trong [README của web client](src/Clients/store-management/README.md).

## Build và kiểm thử

```bash
dotnet test src/Services/Identity/Identity.Test/Identity.Test.csproj --configuration Release
dotnet test src/Services/Organization/Organization.Test/Organization.Test.csproj --configuration Release
dotnet build src/Services/ApiYarnGateway/ApiYarnGateway.csproj --configuration Release
```

Trong thư mục `src/Clients/store-management`, kiểm tra và build web client bằng:

```bash
bun run lint
bun run build
```

GitHub Actions chạy khi có push hoặc pull request. Workflow so sánh đường dẫn thay đổi để chỉ kiểm thử hoặc build phần bị ảnh hưởng: Identity, Organization, gateway, Messaging hoặc web client. Thay đổi trong BuildingBlocks sẽ chạy kiểm tra các service phụ thuộc; thay đổi cấu hình .NET hoặc solution sẽ chạy các job backend. Có thể chạy thủ công toàn bộ workflow bằng **Run workflow** trong tab Actions của GitHub.

## Docker images trên GitHub Actions

Workflow build và publish image backend lên Docker Hub sau khi các kiểm tra backend được chọn đã đạt. Chỉ build các service bị ảnh hưởng; thay đổi contract gRPC hoặc BuildingBlocks sẽ chọn lại Identity và Organization. Thay đổi workflow/.dockerignore hoặc chạy thủ công sẽ chọn cả ba image.

Thêm hai repository secrets trong **Settings → Secrets and variables → Actions**:

| Secret | Giá trị |
| --- | --- |
| `DOCKERHUB_USERNAME` | Tài khoản Docker Hub sở hữu các image repositories |
| `DOCKERHUB_TOKEN` | Docker Hub access token có quyền push vào các repositories đó |

Các image được đặt tên:

- `<DOCKERHUB_USERNAME>/store-management-identity`
- `<DOCKERHUB_USERNAME>/store-management-organization`
- `<DOCKERHUB_USERNAME>/store-management-gateway`

Push vào nhánh mặc định (hiện tại là `main`) hoặc **Run workflow** trên nhánh đó sẽ build và push các tag `sha-<full-commit-sha>` và `latest`. Pull request và các nhánh khác chỉ build, không đăng nhập Docker Hub và không push. Image hiện build cho `linux/amd64`.

Token Docker Hub chỉ được truyền cho bước đăng nhập registry. JWT secret, service key gRPC và connection strings được cấp khi chạy container; không truyền vào build arguments hoặc đóng gói trong image. Workflow này publish ba backend image; frontend hiện tiếp tục lint/build, chưa publish image. Hướng dẫn action chính thức: [Docker GitHub Actions](https://docs.docker.com/build/ci/github-actions/).

## Quy chuẩn backend

Khi thêm hoặc sửa module backend và file C#, hãy tuân thủ [tiêu chuẩn module C#](docs/csharp-module-standard.md). Identity là module tham chiếu cho cấu trúc mới; không dùng Identity như thư viện dùng chung.
