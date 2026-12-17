-- How far was each simulation from the real price?
-- MAE (mean absolute error) is the average size of the miss, in $/MWh.

SELECT
    r.Id         AS RunId,
    r.TradingDay,
    r.PriceModel,                                            -- Costs or Bids
    COUNT(*)     AS Intervals,                               -- should be 288
    CAST(AVG(p.Price) AS decimal(9, 2)) AS ActualAverage,
    CAST(AVG(s.Price) AS decimal(9, 2)) AS SimulatedAverage,
    CAST(AVG(ABS(s.Price - p.Price)) AS decimal(9, 1)) AS MAE
FROM SimulationRuns AS r
JOIN SimulatedPrices AS s                                    -- the 288 prices of each run
    ON s.RunId = r.Id
JOIN PriceIntervals AS p                                     -- the real price at the same time
    ON  p.Region = r.Region
    AND p.SettlementDate = s.SettlementDate
GROUP BY r.Id, r.TradingDay, r.PriceModel                    -- one result row per run
ORDER BY r.PriceModel, r.TradingDay, r.Id;
