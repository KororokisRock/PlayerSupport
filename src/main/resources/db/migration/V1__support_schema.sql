CREATE TABLE accounts (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    username varchar(64) NOT NULL,
    password_hash varchar(100) NOT NULL,
    role varchar(16) NOT NULL CHECK (role IN ('Player', 'Specialist'))
);
CREATE UNIQUE INDEX accounts_username_ci ON accounts (lower(username));

CREATE TABLE auth_tokens (
    digest char(64) PRIMARY KEY,
    account_id integer NOT NULL REFERENCES accounts ON DELETE CASCADE,
    kind varchar(7) NOT NULL CHECK (kind IN ('ACCESS', 'REFRESH')),
    expires_at timestamptz NOT NULL
);
CREATE INDEX auth_tokens_account_expiry ON auth_tokens (account_id, expires_at);

CREATE TABLE categories (
    id integer PRIMARY KEY,
    name varchar(100) NOT NULL UNIQUE
);
INSERT INTO categories VALUES
    (1, 'Чит-репорт'), (2, 'Токсичность'), (3, 'Проблемы с оплатой'), (4, 'Баги и ошибки');

CREATE TABLE statuses (
    id integer PRIMARY KEY,
    name varchar(100) NOT NULL UNIQUE
);
INSERT INTO statuses VALUES (1, 'Открыт'), (2, 'В работе'), (3, 'Закрыт');

CREATE TABLE complaints (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    author_id integer NOT NULL REFERENCES accounts,
    assignee_id integer REFERENCES accounts,
    category_id integer NOT NULL REFERENCES categories,
    status_id integer NOT NULL REFERENCES statuses,
    description text NOT NULL CHECK (char_length(description) BETWEEN 1 AND 4000),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CHECK ((status_id = 1 AND assignee_id IS NULL) OR (status_id IN (2, 3) AND assignee_id IS NOT NULL))
);
CREATE INDEX complaints_author_idx ON complaints (author_id, created_at DESC, id DESC);
CREATE INDEX complaints_filters_idx ON complaints (status_id, category_id);

CREATE TABLE comments (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    complaint_id integer NOT NULL REFERENCES complaints ON DELETE CASCADE,
    author_id integer NOT NULL REFERENCES accounts,
    content text NOT NULL CHECK (char_length(content) BETWEEN 1 AND 4000),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX comments_history_idx ON comments (complaint_id, created_at, id);
