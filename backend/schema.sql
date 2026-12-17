CREATE TABLE IF NOT EXISTS analysts (
 id integer PRIMARY KEY, name text NOT NULL, initials text NOT NULL
);
INSERT INTO analysts VALUES (1,'Maya Chen','MC'),(2,'Omar Haddad','OH'),(3,'Lina Brooks','LB') ON CONFLICT DO NOTHING;
CREATE TABLE IF NOT EXISTS requests (
 id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 title text NOT NULL CHECK (length(title) BETWEEN 5 AND 120),
 subject text NOT NULL CHECK (length(subject) BETWEEN 2 AND 60),
 description text NOT NULL CHECK (length(description) BETWEEN 10 AND 2000),
 priority text NOT NULL CHECK (priority IN ('High','Medium','Low')),
 status text NOT NULL DEFAULT 'New' CHECK (status IN ('New','In review','Completed')),
 owner_id integer REFERENCES analysts(id), due_date date NOT NULL,
 version bigint NOT NULL DEFAULT 1 CHECK (version > 0),
 created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now(),
 CHECK (status = 'New' OR owner_id IS NOT NULL)
);
CREATE TABLE IF NOT EXISTS activity (
 id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
 request_id bigint NOT NULL REFERENCES requests(id),
 kind text NOT NULL, message text NOT NULL CHECK (length(message) BETWEEN 1 AND 2200),
 created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS activity_request_idx ON activity(request_id,id);
