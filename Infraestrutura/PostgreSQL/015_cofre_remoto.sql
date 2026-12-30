BEGIN;
CREATE TABLE IF NOT EXISTS ngs.cofre_pop (
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$' AND pop <> 'local'),
    no text NOT NULL CHECK(no ~ '^[A-Za-z0-9._-]{1,64}$'),
    nome text NOT NULL CHECK(nome ~ '^NGS_CRED_[A-Z0-9_]{1,80}$' AND nome <> 'NGS_CRED_BANCO'),
    revisao bigint NOT NULL CHECK(revisao>0),
    envelope jsonb CHECK(envelope IS NULL OR (jsonb_typeof(envelope)='object' AND octet_length(envelope::text)<=16000)),
    atualizado timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY(pop,no,nome)
);
ALTER TABLE ngs.cofre_pop ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.cofre_pop FROM PUBLIC;
GRANT SELECT,INSERT,UPDATE ON ngs.cofre_pop TO ngs_app;
GRANT SELECT ON ngs.cofre_pop TO ngs_coletor;
DROP POLICY IF EXISTS cofre_admin ON ngs.cofre_pop;
CREATE POLICY cofre_admin ON ngs.cofre_pop TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS cofre_leitura_pop ON ngs.cofre_pop;
CREATE POLICY cofre_leitura_pop ON ngs.cofre_pop FOR SELECT TO ngs_coletor USING(current_user='ngs_pop_'||pop);
COMMIT;
