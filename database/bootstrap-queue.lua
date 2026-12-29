-- Local provisioning only. Never reset an existing group or claim pending jobs.
local key, group = KEYS[1], ARGV[1]
if redis.call('EXISTS', key) == 1 then
    local groups = redis.call('XINFO', 'GROUPS', key)
    if #groups == 1 and groups[1][2] == group then return 'OK' end
    if #groups > 0 or redis.call('XLEN', key) > 0 then
        return redis.error_reply('UNEXPECTED_QUEUE_STATE')
    end
end
return redis.call('XGROUP', 'CREATE', key, group, '0-0', 'MKSTREAM')
