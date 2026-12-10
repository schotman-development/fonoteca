# Host

Starts everything: configuration, sign-in, plugin loading.

Each module keeps its tables in a PostgreSQL database of its own named by a connection string, all of which
must be set: `ConnectionStrings:Library`, `Listening`, `Insights`, `Similarity`, `Acquisition` and `Plugins`
(they may name the same database; each module has its own schema). Settings by module: `Library`,
`Listening`, `Insights`, `Similarity`, `Acquisition` (inbox, target root, providers) and `Plugins` (path,
secret key).
