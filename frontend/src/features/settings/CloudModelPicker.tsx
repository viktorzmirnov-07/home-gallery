import { useState } from "react";
import {
  Box,
  Link,
  Radio,
  RadioGroup,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from "@mui/material";
import { visionPricing } from "./visionPricing";

const dollars = new Intl.NumberFormat("en-US", {
  style: "currency",
  currency: "USD",
  maximumFractionDigits: 4,
});

export const CloudModelPicker = ({
  provider,
  model,
  onChange,
}: {
  provider: string;
  model: string;
  onChange: (model: string) => void;
}) => {
  const pricing = visionPricing[provider];
  const listed = pricing?.models.find((entry) => entry.id === model.trim());
  const [useCustom, setUseCustom] = useState(!listed);
  const [customId, setCustomId] = useState(listed ? "" : model);

  const select = (id: string) => {
    setUseCustom(!id);
    onChange(id || customId);
  };

  return (
    <Stack spacing={1}>
      {pricing && (
        <>
          <Stack
            direction="row"
            sx={{ alignItems: "baseline", gap: 1, flexWrap: "wrap" }}
          >
            <Typography variant="subtitle2" component="h3">
              Vision model
            </Typography>
            <Typography variant="caption" color="text.secondary">
              Standard USD rates per 1M tokens
            </Typography>
          </Stack>
          <RadioGroup
            aria-label="Vision model"
            value={useCustom ? "" : model}
            onChange={(_, id) => select(id)}
          >
            <Table
              size="small"
              aria-label="Vision model pricing"
              sx={{
                tableLayout: "fixed",
                "& .MuiTableCell-root": { px: { xs: 0.6, sm: 1.25 }, py: 0.5 },
                "& .MuiTableCell-alignRight": {
                  fontVariantNumeric: "tabular-nums",
                },
              }}
            >
              <TableHead>
                <TableRow>
                  <TableCell>Model</TableCell>
                  <TableCell align="right" sx={{ width: { xs: 57, sm: 88 } }}>
                    Input
                  </TableCell>
                  <TableCell align="right" sx={{ width: { xs: 60, sm: 88 } }}>
                    Output
                  </TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {pricing.models.map((entry) => (
                  <TableRow
                    key={entry.id}
                    hover
                    selected={!useCustom && listed?.id === entry.id}
                    onClick={() => select(entry.id)}
                    sx={{ cursor: "pointer" }}
                  >
                    <TableCell component="th" scope="row">
                      <Box
                        sx={{
                          display: "flex",
                          alignItems: "center",
                          gap: 0.75,
                        }}
                      >
                        <Radio
                          size="small"
                          value={entry.id}
                          slotProps={{ input: { "aria-label": entry.name } }}
                          sx={{ p: 0.45 }}
                        />
                        <Box sx={{ minWidth: 0, overflowWrap: "anywhere" }}>
                          <Typography variant="body2" title={entry.id}>
                            {entry.name}
                          </Typography>
                          {entry.note && (
                            <Typography
                              variant="caption"
                              color="text.secondary"
                            >
                              {entry.note}
                            </Typography>
                          )}
                        </Box>
                      </Box>
                    </TableCell>
                    <TableCell align="right">
                      {dollars.format(entry.input)}
                    </TableCell>
                    <TableCell align="right">
                      {dollars.format(entry.output)}
                    </TableCell>
                  </TableRow>
                ))}
                <TableRow
                  hover
                  selected={useCustom}
                  onClick={() => select("")}
                  sx={{ cursor: "pointer" }}
                >
                  <TableCell component="th" scope="row">
                    <Box
                      sx={{ display: "flex", alignItems: "center", gap: 0.75 }}
                    >
                      <Radio
                        size="small"
                        value=""
                        slotProps={{
                          input: { "aria-label": "Custom model ID" },
                        }}
                        sx={{ p: 0.45 }}
                      />
                      Custom model ID
                    </Box>
                  </TableCell>
                  <TableCell align="right">
                    {useCustom && listed ? dollars.format(listed.input) : "—"}
                  </TableCell>
                  <TableCell align="right">
                    {useCustom && listed ? dollars.format(listed.output) : "—"}
                  </TableCell>
                </TableRow>
              </TableBody>
            </Table>
          </RadioGroup>
          {pricing.note && (
            <Typography variant="caption" color="text.secondary">
              {pricing.note}
            </Typography>
          )}
          <Typography variant="caption" color="text.secondary">
            <Link href={pricing.source} target="_blank" rel="noreferrer">
              Provider pricing
            </Link>{" "}
            · Checked <time dateTime={pricing.checked}>{pricing.checked}</time>
          </Typography>
        </>
      )}
      {(!pricing || useCustom) && (
        <TextField
          fullWidth
          required
          label="Vision model ID"
          value={model}
          onChange={(e) => {
            setCustomId(e.target.value);
            onChange(e.target.value);
          }}
          helperText={
            model && !listed
              ? "Pricing unavailable for this model ID."
              : "Enter a model ID that accepts images."
          }
        />
      )}
    </Stack>
  );
};
