# Director — Loosely Coupled Monolith
# Development workflow: make up → make logs → work → make down

.PHONY: up down build rebuild logs ps status clean cloc

# Start the full stack
up:
	docker compose up -d

# Stop and remove containers
down:
	docker compose down

# Build all Docker images
build:
	docker compose build

# Rebuild (no cache) and restart
rebuild:
	docker compose build --no-cache
	docker compose up -d

# Follow logs from all services
logs:
	docker compose logs -f

# Show running services
ps:
	docker compose ps

# Show health status of all services
status:
	@echo "=== Container status ==="
	docker compose ps --format "table {{.Name}}\t{{.Status}}\t{{.Ports}}"
	@echo ""
	@echo "=== RabbitMQ queues ==="
	@curl -s http://guest:guest@localhost:15672/api/queues 2>/dev/null | \
		python3 -c "import sys,json; data=json.load(sys.stdin); [print(f'  {q[\"name\"]:40s} {q[\"messages_ready\"]:>5d} ready  {q[\"consumers\"]:>3d} consumers') for q in data]" 2>/dev/null || echo "  (RabbitMQ not reachable — is the stack up?)"

# Count lines of code (excluding auto-generated files, dependencies, and build artifacts)
cloc:
	@echo "=== Lines of Code ==="
	@cloc \
		LooselyCoupledMonolith/ \
		Features/ \
		DirectorWorkers/ \
		frontend-vue/src/ \
		frontend/ \
		lcm-ai-orchestrator/ \
		plugins/ \
		docs/ \
		--exclude-dir=node_modules,bin,obj,dist,public,.sisyphus,.angular,cache,vite,deps,.venv,venv,__pycache__ \
		--exclude-ext=css,scss,less,json,xml,yaml,yml,sql \
		--not-match-f='\.(generated|Designer|\.AssemblyInfo|\.GlobalUsings|\.ico|\.png|\.jpg|\.jpeg|\.gif|\.svg|\.woff2?|\.ttf|\.eot)$$' \
		--not-match-f='\.min\.(js|css)$$' \
		--not-match-f='\.lock$$' \
		--not-match-f='\.env\.' \
		--not-match-f='\.db$$' \
		--not-match-f='\.csproj$$' \
		--not-match-f='\.sln$$' \
		--not-match-f='\.config$$' \
		--not-match-f='\.DotSettings' \
		--quiet || echo "cloc not installed — install with: sudo apt install cloc"

# Remove all volumes (WARNING: deletes data)
clean:
	docker compose down -v
