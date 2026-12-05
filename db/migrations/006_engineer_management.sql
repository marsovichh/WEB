-- Управление учётными записями инженеров и статистика выполненных работ.
-- Мягкое удаление сохраняет заявки и их историю.

ALTER TABLE users
    ADD COLUMN IF NOT EXISTS is_active BOOLEAN NOT NULL DEFAULT TRUE;

ALTER TABLE service_requests
    ADD COLUMN IF NOT EXISTS assigned_at TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS completed_by_user_id INT;

-- Для старых заявок используем дату создания как консервативную оценку начала работы.
UPDATE service_requests
SET assigned_at = created_at
WHERE assignee_user_id IS NOT NULL AND assigned_at IS NULL;

-- Для уже закрытых исторических заявок сохраняем текущего назначенного инженера
-- как исполнителя, если отдельный исполнитель ранее не фиксировался.
UPDATE service_requests
SET completed_by_user_id = assignee_user_id
WHERE status = 'Closed'
  AND completed_at IS NOT NULL
  AND assignee_user_id IS NOT NULL
  AND completed_by_user_id IS NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'fk_service_requests_completed_by_user'
          AND conrelid = 'service_requests'::regclass
    ) THEN
        ALTER TABLE service_requests
            ADD CONSTRAINT fk_service_requests_completed_by_user
            FOREIGN KEY (completed_by_user_id) REFERENCES users(id);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS users_role_active_idx ON users(role, is_active);
CREATE INDEX IF NOT EXISTS requests_completed_by_idx ON service_requests(completed_by_user_id);
CREATE INDEX IF NOT EXISTS requests_assigned_at_idx ON service_requests(assigned_at);
