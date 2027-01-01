SPEC := ../../specs/asyncapi.yaml
GEN_DIR := Generated
STAMP := $(GEN_DIR)/.stamp

.PHONY: generate clean

generate: $(STAMP)

$(STAMP): $(SPEC)
	@mkdir -p $(GEN_DIR)
	npm exec --no -- asyncapi generate models csharp $(SPEC) -o $(GEN_DIR) --namespace=Monopoly.Client.Generated
	@touch $(STAMP)

clean:
	rm -rf $(GEN_DIR)
