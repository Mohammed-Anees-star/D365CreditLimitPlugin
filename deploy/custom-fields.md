# Custom Fields Required in D365

Create these fields before deploying the plugin. All should be added to the **Default Solution** or your managed solution.

## On Opportunity (`opportunity`)

| Display Name          | Schema Name                     | Type               | Notes                                    |
|-----------------------|---------------------------------|--------------------|------------------------------------------|
| Credit Check Passed   | `hly_creditcheckpassed`         | Two Options (Bool) | Stamped true/false by plugin on each save |
| Credit Check Message  | `hly_creditcheckmessage`        | Multiple Lines Text (2000) | Human-readable result from plugin |

## On Account (`account`)

| Display Name   | Schema Name        | Type               | Notes                                        |
|----------------|--------------------|--------------------|----------------------------------------------|
| Credit Hold    | `hly_credithold`   | Two Options (Bool) | Set by Finance to hard-block all opportunities |

> **Note:** The `creditlimit` field on Account is an **out-of-the-box** D365 field (Money). No custom field needed.

## Steps to Create (Power Apps Maker Portal)

1. Go to https://make.powerapps.com → Tables → Opportunity → Columns → + New column
2. Repeat for each row above, matching the exact schema name prefix `hly_`
3. Save and **Publish** all customisations before deploying the plugin assembly
