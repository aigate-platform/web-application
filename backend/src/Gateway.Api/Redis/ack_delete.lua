#!lua flags=allow-oom
-- EVAL <script> 1 <stream> <entry-id>
-- CALLER MUST establish durable terminal / definitive absence / invalid transport.
-- This script cannot verify PostgreSQL. One group per stream; no other consumers/groups.
local groups = { ['jobs:generation']='routing-workers', ['jobs:files']='file-workers', ['jobs:indexing']='ml-workers' }
if #KEYS ~= 1 or #ARGV ~= 1 then return redis.error_reply('INVALID_QUEUE_ARGUMENTS') end
local group = groups[KEYS[1]]
if not group then return redis.error_reply('INVALID_QUEUE') end
if not string.match(ARGV[1], '^%d+%-%d+$') then return redis.error_reply('INVALID_ENTRY_ID') end
local existing = redis.call('XINFO', 'GROUPS', KEYS[1])
if #existing ~= 1 or existing[1][2] ~= group then return redis.error_reply('QUEUE_UNAVAILABLE') end
local acked = redis.call('XACK',KEYS[1],group,ARGV[1])
local deleted = redis.call('XDEL',KEYS[1],ARGV[1])
return {acked,deleted}
