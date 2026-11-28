#!/usr/bin/env bash
set -euo pipefail

cd -- "$(dirname -- "${BASH_SOURCE[0]}")"

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

as_root() {
    if (( EUID == 0 )); then
        "$@"
    else
        command -v sudo >/dev/null || fail 'Для установки Docker нужен root или sudo.'
        sudo "$@"
    fi
}

install_docker() {
    # shellcheck source=/etc/os-release
    . /etc/os-release
    local suite=${UBUNTU_CODENAME:-${VERSION_CODENAME:-}}
    [[ ${ID:-} == ubuntu && -n $suite ]] || fail 'Автоматическая установка Docker поддерживает Ubuntu.'

    as_root apt-get update
    as_root apt-get install -y ca-certificates curl
    as_root install -d -m 0755 /etc/apt/keyrings

    if [[ ! -s /etc/apt/keyrings/docker.asc ]]; then
        (
            key_file=$(mktemp)
            trap 'rm -f -- "$key_file"' EXIT
            curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o "$key_file"
            as_root install -m 0644 "$key_file" /etc/apt/keyrings/docker.asc
        )
    fi

    if [[ ! -e /etc/apt/sources.list.d/docker.sources ]]; then
        as_root tee /etc/apt/sources.list.d/docker.sources >/dev/null <<EOF
Types: deb
URIs: https://download.docker.com/linux/ubuntu
Suites: $suite
Components: stable
Architectures: $(dpkg --print-architecture)
Signed-By: /etc/apt/keyrings/docker.asc
EOF
    fi

    as_root apt-get update
    as_root apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
    as_root systemctl enable --now docker
}

select_docker() {
    command -v docker >/dev/null || fail 'Docker не найден. Сначала выполните ./app.sh init.'
    docker_cmd=(docker)
    if ! docker info >/dev/null 2>&1; then
        if (( EUID != 0 )) && command -v sudo >/dev/null; then
            docker_cmd=(sudo docker)
        fi
        "${docker_cmd[@]}" info >/dev/null || fail 'Docker недоступен. Проверьте, что сервис docker запущен.'
    fi
    "${docker_cmd[@]}" compose version >/dev/null || fail 'Docker Compose не найден. Выполните ./app.sh init.'
}

new_password() {
    od -An -v -tx1 -N24 /dev/urandom | tr -d ' \n'
}

create_env() {
    if [[ -e .env || -L .env ]]; then
        return
    fi

    local database_password player_password specialist_password
    database_password=$(new_password)
    player_password=$(new_password)
    specialist_password=$(new_password)
    (
        umask 077
        set -o noclobber
        sed -e "s/^POSTGRES_PASSWORD=$/POSTGRES_PASSWORD=$database_password/" \
            -e "s/^SEED_PLAYER_PASSWORD=$/SEED_PLAYER_PASSWORD=$player_password/" \
            -e "s/^SEED_SPECIALIST_PASSWORD=$/SEED_SPECIALIST_PASSWORD=$specialist_password/" \
            .env.example > .env
    )
    printf 'Создан .env с паролями PostgreSQL и тестовых аккаунтов.\n'
}

usage() {
    printf 'Использование: %s {init|start|stop}\n' "$0"
}

[[ $# == 1 ]] || { usage >&2; exit 2; }
case $1 in
    init)
        if ! command -v docker >/dev/null || ! docker compose version >/dev/null 2>&1 \
            || ! docker buildx version >/dev/null 2>&1; then
            install_docker
        elif ! docker info >/dev/null 2>&1 && ! systemctl is-active --quiet docker; then
            as_root systemctl enable --now docker
        fi
        select_docker
        create_env
        printf 'Инициализация завершена. Запуск: ./app.sh start\n'
        ;;
    start | stop)
        [[ -f .env ]] || fail 'Файл .env не найден. Сначала выполните ./app.sh init.'
        select_docker
        if [[ $1 == start ]]; then
            "${docker_cmd[@]}" compose up -d --build --wait --wait-timeout 180
        else
            "${docker_cmd[@]}" compose stop
        fi
        ;;
    *) usage >&2; exit 2 ;;
esac
