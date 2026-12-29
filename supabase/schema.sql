begin;

create table public.scores (
    id bigint generated always as identity primary key,
    user_id uuid not null default auth.uid(),
    nickname text,
    score integer not null,
    created_at timestamptz not null default now()
);

create table public.saves (
    user_id uuid primary key default auth.uid(),
    nickname text,
    best_score integer not null default 0,
    play_count integer not null default 0,
    total_lines integer not null default 0,
    updated_at timestamptz not null default now()
);

alter table public.scores enable row level security;
alter table public.saves enable row level security;

-- 프로젝트의 기본 권한을 걷어내고, 두 역할에 필요한 권한만 부여한다.
revoke all privileges on table public.scores, public.saves from public, anon, authenticated;
grant select on table public.scores to anon, authenticated;
grant insert on table public.scores to authenticated;
grant select, insert, update on table public.saves to authenticated;

create policy scores_select on public.scores
    for select to anon, authenticated
    using (true);

create policy scores_insert_own on public.scores
    for insert to authenticated
    with check ((select auth.uid()) = user_id);

create policy saves_select_own on public.saves
    for select to authenticated
    using ((select auth.uid()) = user_id);

create policy saves_insert_own on public.saves
    for insert to authenticated
    with check ((select auth.uid()) = user_id);

create policy saves_update_own on public.saves
    for update to authenticated
    using ((select auth.uid()) = user_id)
    with check ((select auth.uid()) = user_id);

alter publication supabase_realtime add table public.scores;

commit;
